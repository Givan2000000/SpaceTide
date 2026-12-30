using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>The one color a chart keeps while its key is pointed at, everything else being dark then.  Without one it shows them all.</summary>
    struct Spotlight
    {
        uint _file, _kind, _age;   // the color of files, and the ones folders have for it

        internal bool On { get; private set; }

        /// <summary>False when that changes nothing.</summary>
        internal bool Set(uint? color)
        {
            uint file = (color ?? 0) & 0xFFFFFF;
            if (On == color.HasValue && file == _file) return false;
            On = color.HasValue;
            _file = file;
            _kind = Visuals.Shade(0xFF000000 | file, Visuals.KindOfFolder) & 0xFFFFFF;
            _age = Visuals.Shade(0xFF000000 | file, Visuals.AgeOfFolder) & 0xFFFFFF;
            return true;
        }

        internal bool Keeps(uint color) => !On || (color &= 0xFFFFFF) == _file || color == _kind || color == _age;

        internal uint Seen(uint color) => Keeps(color) ? color : Theme.TrackArgb;

        internal Brush LettersOn(uint color) => Keeps(color) ? Theme.LettersOn(color) : Theme.ChartFaint;
    }
}
