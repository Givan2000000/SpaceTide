using System;
using System.Globalization;
using System.Windows.Data;

namespace Spacetide.UI
{
    /// <summary>A bound English word, such as a scan's status, shown in the reader's language (of several wordings the first). The value itself stays
    /// English, so the triggers that compare it still match.</summary>
    public sealed class Said : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is string s ? Words.Get(s.Split('|')[0]) : value;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
