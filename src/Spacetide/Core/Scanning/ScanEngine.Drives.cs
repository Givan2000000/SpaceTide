using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Scanning
{
    public static partial class ScanEngine
    {
        // A drive belongs to one selection at a time. A change of selection can take the reader, its counters and
        // its result together. Only the parent stop changes. The reader keeps the same token and Pause throughout.
        internal sealed class DriveJob
        {
            internal readonly ScanProgress Progress;
            internal readonly GroupResult Result = new GroupResult();
            internal readonly Pulse Pulse;
            internal readonly CancellationTokenSource Stop = new CancellationTokenSource();
            internal readonly List<string> Paths;
            internal readonly Task Worker;
            CancellationTokenRegistration _link;
            volatile Action _check;
            volatile ScanProgress _owner;

            internal DriveJob(List<string> paths, ScanOptions options, ScanProgress owner, CancellationToken token,
                Dictionary<string, FileTree> baselines)
            {
                Paths = paths;
                Progress = new ScanProgress { Live = owner.Live, Pause = owner.Pause };
                if (options.Background) Progress.WorkerPriority = ThreadPriority.BelowNormal;
                Pulse = new Pulse(Progress);
                Attach(owner, token);
                Worker = Task.Factory.StartNew(() =>
                {
                    Progress.RestartClock();
                    try
                    {
                        StuckCalls.Guard(Stop.Token, own =>
                        {
                            Pulse.Calls = own;
                            ScanGroup(Result, Paths, options, Progress, Stop.Token, this, baselines);
                            return true;
                        });
                    }
                    catch (OperationCanceledException) when (Pulse.Left || Stop.IsCancellationRequested && _owner?.KeepFinished == true) { }
                    Progress.FinishDrive();
                }, Stop.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }

            // All drives see Stop even before their individual cancellation callbacks have run.
            internal void CheckStop() => _check?.Invoke();

            internal void Attach(ScanProgress owner, CancellationToken token)
            {
                _owner = owner;
                _check = token.ThrowIfCancellationRequested;
                _link = token.Register(Stop.Cancel);
            }

            internal void PassTo(LiveScan next)
            {
                _link.Dispose();
                _check = null;
                _owner = null;
                foreach (string path in Paths)
                {
                    int index = Array.FindIndex(next.Parts, part => string.Equals(part.Path, path, StringComparison.OrdinalIgnoreCase));
                    next.Parts[index] = Progress.Live.For(path);
                }
                Progress.Live = next;
            }

            internal void Release()
            {
                _link.Dispose();
                if (Worker.IsCompleted)
                {
                    _ = Worker.Exception;
                    Stop.Dispose();
                }
                else
                {
                    Stop.Cancel();
                    Worker.ContinueWith(late => { _ = late.Exception; Stop.Dispose(); }, TaskScheduler.Default);
                }
            }
        }

        // Frozen while the foreground window takes the matching drives. Never hold this lock over a disk read.
        internal sealed class DriveSelection
        {
            internal readonly Dictionary<string, DriveJob> Jobs = new Dictionary<string, DriveJob>(StringComparer.OrdinalIgnoreCase);
            internal volatile bool Passed;
            internal WorkPause Pause;
            internal DateTime Started;
            internal FileTree KeptFrom;
            internal HashSet<string> KeptRoots;
            internal ScanOptions Options;
            internal bool Open, Claimed;

            internal bool Pass(LiveScan next, ScanOptions options)
            {
                lock (this)
                {
                    if (!Open || Passed || Options.Metric != options.Metric || Options.RecentDays != options.RecentDays ||
                        Options.Method != options.Method || Options.KeepRefreshState != options.KeepRefreshState) return false;
                    var roots = new HashSet<string>(next.Parts.Select(p => p.Path), StringComparer.OrdinalIgnoreCase);
                    var incoming = next.Drives;
                    foreach (var pair in Jobs)
                    {
                        var job = pair.Value;
                        if (job.Stop.IsCancellationRequested || job.Pulse.Left || job.Worker.IsFaulted || job.Worker.IsCanceled ||
                            !job.Paths.All(roots.Contains)) continue;
                        // Folders on one volume share one reader. A different group on that volume needs a new one.
                        if (roots.Any(path => ScanSet.Contains(pair.Key, path) && KeptRoots?.Contains(path) != true &&
                            !job.Paths.Contains(path, StringComparer.OrdinalIgnoreCase))) continue;
                        job.PassTo(next);
                        incoming.Jobs.Add(pair.Key, job);
                    }
                    if (KeptRoots != null && KeptRoots.Overlaps(roots))
                    {
                        incoming.KeptFrom = KeptFrom;
                        incoming.KeptRoots = KeptRoots;
                    }
                    if (incoming.Jobs.Count == 0 && incoming.KeptFrom == null) return false;
                    foreach (string drive in incoming.Jobs.Keys) Jobs.Remove(drive);
                    incoming.Pause = Pause;
                    next.SetStarted = incoming.Started = Started;
                    Passed = true;
                    return true;
                }
            }

            internal void Release()
            {
                lock (this)
                {
                    Open = false;
                    Options = null;
                    KeptFrom = null;
                    KeptRoots = null;
                    foreach (var job in Jobs.Values) job.Release();
                    Jobs.Clear();
                }
            }
        }
    }
}
