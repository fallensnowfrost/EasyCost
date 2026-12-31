using System.Windows;
using System.Windows.Media;

namespace EasyCost.Desktop;

public static class UiFonts
{
    public static FontFamily Body { get; } = new(
        new Uri("pack://application:,,,/EasyCost.Desktop;component/"),"./Assets/Fonts/#MiSans");
    public static FontFamily Amount=>Body;
    // Match the official TTF files' OS/2 weight classes instead of WPF's 400/500/600/700.
    public static FontWeight Normal=>FontWeight.FromOpenTypeWeight(330);
    public static FontWeight Medium=>FontWeight.FromOpenTypeWeight(380);
    public static FontWeight SemiBold=>FontWeight.FromOpenTypeWeight(520);
    public static FontWeight Bold=>FontWeight.FromOpenTypeWeight(630);
}
