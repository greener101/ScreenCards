namespace ScreenCards;

internal static class AppVersion
{
    internal const string Number = "1.0.0";
    internal const string Channel = "Stable";
    internal const int Build = 20;
    internal const string Technical = Number;
    internal static string Display => $"Version {Number}  ·  {Channel}  ·  Build {Build}";
}
