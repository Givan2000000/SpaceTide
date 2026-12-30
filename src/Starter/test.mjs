// Run the test build against a local server with node src/Starter/test.mjs
//     <the test copy> <an empty folder> <the full app's signed installer> <SpaceTide Free's signed installer>
// No real installer runs. The launch check uses a stand-in that exits immediately.
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { spawn, execFileSync } from "node:child_process";
import { createServer } from "node:http";
import { copyFileSync, existsSync, mkdirSync, openSync, closeSync, readFileSync, readdirSync, rmSync, writeFileSync } from "node:fs";
import { arch, release } from "node:os";
import { join, resolve } from "node:path";

const [starter, folder, fullFile, freeFile] = process.argv.slice(2).map(p => resolve(p));
assert(freeFile, "Name the test copy, an empty folder and the two installers.");
assert.equal(readdirSync(folder).length, 0, "The folder is not empty.");
// The normal downloader ignores test arguments and would start a real installation.
const starterBytes = readFileSync(starter);
for (const option of ["--port", "--do-not-start", "--report"]) {
  assert(starterBytes.includes(Buffer.from(option + "\0", "utf16le")), "Build the downloader with -Tests first.");
}
const full = readFileSync(fullFile), free = readFileSync(freeFile);
const sha = bytes => createHash("sha256").update(bytes).digest("hex");
// A synthetic license for the loopback server. Include letters and digits to test case handling.
const KEY = "TEST2345".repeat(2);

const file = (bytes, { version = "1.5.2", digest = sha(bytes), headers = {} } = {}) => response => {
  response.writeHead(200, { "content-length": bytes.length, "x-spacetide-version": version, "x-spacetide-sha256": digest, ...headers });
  response.end(bytes);
};
const status = (code, headers = {}) => response => { response.writeHead(code, headers); response.end("{}"); };

let number = 0;
// a server of its own for each check: on.answer says what it answers, on.asked holds what it was asked
async function serve() {
  const on = { asked: [], answer: null };
  const server = createServer((request, response) => {
    let body = "";
    request.on("data", part => body += part).on("end", () => {
      on.asked.push({ method: request.method, url: request.url, body, agent: request.headers["user-agent"], cookie: request.headers.cookie, windows: request.headers["x-spacetide-windows"] });
      on.answer(response, body, on.asked.length);
    });
  });
  await new Promise(done => server.listen(0, "127.0.0.1", done));
  on.port = server.address().port;
  on.close = () => server.close();
  // one run: what the starter wrote down, and that it left nothing behind
  on.run = async (name, args = [], during) => {
    const here = join(folder, String(++number)), temp = join(here, "temp"), report = join(here, "report.txt"), program = join(here, name);
    mkdirSync(temp, { recursive: true });
    copyFileSync(starter, program);
    on.asked = [];
    const child = spawn(program, ["--port", on.port, "--report", report, ...args], { env: { ...process.env, TEMP: temp, TMP: temp }, stdio: "ignore" });
    const ended = new Promise((done, fail) => { child.on("exit", done); child.on("error", fail); });
    const late = setTimeout(() => child.kill(), 20000);
    if (during) await during(temp, report);
    assert.equal(await ended, 0, name);
    clearTimeout(late);
    assert.deepEqual(readdirSync(temp), [], name + ": it leaves nothing in the temporary folder");
    return existsSync(report) ? readFileSync(report, "utf8").trim().split(/\r?\n/).map(line => { const [what, path, said] = line.split("\t"); return { what, path, said }; }) : [];
  };
  on.wrong = async (name, what, why) => assert.equal(whats(await on.run(name, quiet)), what, why);
  return on;
}
const whats = said => said.map(one => one.what).join(", ");
const quiet = ["--do-not-start"], checks = [];
const check = (what, test) => checks.push({ what, test });

// ---- the key in its name
check("no key: SpaceTide Free, asked for without a word", async on => {
  on.answer = file(free);
  for (const name of ["SpaceTide-setup.exe", "SpaceTide-setup (1).exe", "setup.exe", "SpaceTide-setup-download.exe", "SpaceTide-setup - Copy.exe"]) {
    const said = await on.run(name, quiet);
    assert.equal(whats(said), "would start, ready", name);
    assert.match(said[0].path, /\\SpaceTide setup [0-9a-f]{16}\\SpaceTide-Free-1\.5\.2-setup\.exe$/);
    assert.deepEqual(on.asked, [{ method: "POST", url: "/api/setup", body: "", agent: "SpaceTide setup/1.0", cookie: undefined, windows: release() + " " + arch() }]);
  }
});
check("a key: the full app, under a name Setup finds the key in", async on => {
  on.answer = file(full);
  for (const name of [`SpaceTide-setup-${KEY}.exe`, `SpaceTide-setup-${KEY} (1).exe`, `spacetide-setup-${KEY.toLowerCase()}.exe`, `SpaceTide-setup-${KEY} - Copy.exe`]) {
    const said = await on.run(name, quiet);
    assert.equal(whats(said), "would start, ready", name);
    assert(said[0].path.endsWith(`\\SpaceTide-1.5.2-setup-${KEY}.exe`), said[0].path);
    assert.equal(on.asked[0].body, "license1." + KEY);
  }
});
check("a part of a key is missing: it says so and asks nobody", async on => {
  for (const name of [`SpaceTide-setup-${KEY.slice(1)}.exe`, `SpaceTide-setup-${KEY}A.exe`, `SpaceTide-setup-${KEY}1.exe`, `SpaceTide-setup-${KEY}O.exe`,
    "SpaceTide-setup-ABCDEFGH234567O9.exe", "SpaceTide-setup-AB0DEFGH23456789.exe"]) {
    const said = await on.run(name, quiet);
    assert.equal(whats(said), "refused", name);
    assert.match(said[0].said, /license key does not work/);
    assert.equal(on.asked.length, 0);
  }
});

// ---- what may not be opened
check("the other edition is not opened", async on => {
  on.answer = file(free);
  await on.wrong(`SpaceTide-setup-${KEY}.exe`, "failed", "Free for a key");
  on.answer = file(full);
  await on.wrong("SpaceTide-setup.exe", "failed", "the full app without a key");
});
check("a changed file is not opened, whatever its SHA-256", async on => {
  const changed = Buffer.from(free);
  changed[changed.length >> 1] ^= 1;
  on.answer = file(changed, { digest: sha(free) });
  await on.wrong("SpaceTide-setup.exe", "failed", "not the SHA-256 the server names");
  on.answer = file(changed);
  await on.wrong("SpaceTide-setup.exe", "failed", "its signature no longer holds");
  on.answer = file(starterBytes);
  await on.wrong("SpaceTide-setup.exe", "failed", "not signed");
  on.answer = file(readFileSync(process.execPath));
  await on.wrong("SpaceTide-setup.exe", "failed", "signed by someone else");
});
check("an answer without what it needs is no installer", async on => {
  for (const headers of [{ version: "" }, { version: "..\\..\\x" }, { version: "1.5.2-beta" }, { digest: "" }, { digest: "abc" }, { version: "1".repeat(40) }]) {
    on.answer = file(free, headers);
    await on.wrong("SpaceTide-setup.exe", "failed", JSON.stringify(headers));
  }
  on.answer = response => { response.writeHead(200, { "content-length": 300 * 2 ** 20, "x-spacetide-version": "1.5.2", "x-spacetide-sha256": sha(free) }); response.flushHeaders(); };
  await on.wrong("SpaceTide-setup.exe", "failed", "far too large");
});

// ---- the server
check("what the server says", async on => {
  on.answer = status(403, { "x-spacetide-key": "refused" });
  await on.wrong(`SpaceTide-setup-${KEY}.exe`, "refused", "the shop does not take the key");
  // (without the shop's word for it, a 403 is a filter's or a wall's in front of the shop)
  for (const [code, name, what] of [[403, `SpaceTide-setup-${KEY}.exe`, "failed"], [403, "SpaceTide-setup.exe", "failed"], [404, `SpaceTide-setup-${KEY}.exe`, "failed"],
    [410, "SpaceTide-setup.exe", "failed"], [429, "SpaceTide-setup.exe", "stopped"], [500, "SpaceTide-setup.exe", "stopped"], [503, `SpaceTide-setup-${KEY}.exe`, "stopped"]]) {
    on.answer = status(code);
    await on.wrong(name, what, String(code));
  }
  on.answer = status(302, { location: `http://127.0.0.1:${on.port}/elsewhere` });
  await on.wrong(`SpaceTide-setup-${KEY}.exe`, "failed", "it follows no redirect");
  assert.equal(on.asked.length, 1);
});
check("a download that breaks off, and Try again", async on => {
  on.answer = (response, body, times) => {
    if (times > 2) return file(free)(response);
    response.writeHead(200, { "content-length": free.length, "x-spacetide-version": "1.5.2", "x-spacetide-sha256": sha(free) });
    response.write(free.subarray(0, 700000), () => setTimeout(() => response.destroy(), 50));
  };
  const said = await on.run("SpaceTide-setup.exe", [...quiet, "--press", "2"]);
  assert.equal(whats(said), "stopped, stopped, would start, ready");
  assert.match(said[0].said, /stopped before it was complete/);
});
check("a file that comes in pieces, without its length", async on => {
  const pieces = (bytes, headers) => response => {
    response.writeHead(200, { "x-spacetide-version": "1.5.2", "x-spacetide-sha256": sha(free), ...headers });
    response.end(bytes);
  };
  on.answer = pieces(free, {});
  await on.wrong("SpaceTide-setup.exe", "would start, ready");
  on.answer = pieces(free, { "x-spacetide-size": free.length });
  await on.wrong("SpaceTide-setup.exe", "would start, ready");
  on.answer = pieces(free.subarray(0, 900000), { "x-spacetide-size": free.length });
  await on.wrong("SpaceTide-setup.exe", "stopped", "the shop's own word for the size shows that some of it is missing");
});
check("no answer at all", async on => {
  on.answer = response => response.destroy();
  await on.wrong("SpaceTide-setup.exe", "stopped", "a broken connection");
});
check("Cancel ends it at once, also while the server is silent", async on => {
  for (const silent of [() => {}, response => { response.writeHead(200, { "content-length": free.length, "x-spacetide-version": "1.5.2", "x-spacetide-sha256": sha(free) }); response.write(free.subarray(0, 900000)); }]) {
    on.answer = silent;
    const began = Date.now();
    const said = await on.run("SpaceTide-setup.exe", [...quiet, "--cancel-after", "700"]);
    assert.deepEqual(said, []);
    assert(Date.now() - began < 5000);
  }
});

// ---- the installer it holds
check("no one changes, moves or removes the checked file before it opens", async on => {
  on.answer = file(free);
  const said = await on.run("SpaceTide-setup.exe", quiet, async (temp, report) => {
    while (!existsSync(report)) await new Promise(done => setTimeout(done, 20));
    const path = readFileSync(report, "utf8").split("\t")[1];
    assert.equal(sha(readFileSync(path)), sha(free));
    for (const how of ["r+", "a"]) assert.throws(() => closeSync(openSync(path, how)), how);
    assert.throws(() => rmSync(path));
    assert.throws(() => execFileSync("cmd", ["/c", "ren", join(path, ".."), "elsewhere"], { stdio: "ignore" }));
  });
  assert.equal(whats(said), "would start, ready");
});
check("it opens the file, waits for it and clears up", async on => {
  // a program that writes down its own path and ends: Windows' own compiler makes it
  const source = join(folder, "stand-in.cs"), standIn = join(folder, "stand-in.exe"), trace = join(folder, "trace.txt");
  writeFileSync(source, `using System; using System.IO; using System.Reflection; using System.Threading;
[assembly: AssemblyProduct("SpaceTide")]
class StandIn { [STAThread] static void Main(string[] all) { Thread.Sleep(1500);
  File.WriteAllText(@"${trace}", Assembly.GetExecutingAssembly().Location + "|" + Environment.CurrentDirectory + "|" + all.Length); } }`);
  execFileSync(join(process.env.WINDIR, "Microsoft.NET", "Framework64", "v4.0.30319", "csc.exe"), ["/nologo", "/target:winexe", "/out:" + standIn, source]);
  on.answer = file(readFileSync(standIn));
  const said = await on.run(`SpaceTide-setup-${KEY}.exe`, ["--any-signer"]);
  assert.equal(whats(said), "started, ready");
  const [path, directory, count] = readFileSync(trace, "utf8").split("|");
  assert.equal(path.toLowerCase(), said[0].path.toLowerCase());
  assert.equal(directory.toLowerCase(), join(path, "..").toLowerCase());
  assert.equal(count, "0");
});

// two at a time
const waiting = [...checks];
await Promise.all([1, 2].map(async () => {
  for (let one; (one = waiting.shift());) {
    const on = await serve();
    try { await one.test(on); } catch (e) { console.error("FAILED: " + one.what); throw e; }
    on.close();
  }
}));
for (const { what } of checks) console.log("  " + what);
console.log("STARTER PASSED (" + checks.length + " checks)");
process.exit(0);
