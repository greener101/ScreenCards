namespace ScreenCards;

internal static class AppVersion
{
    internal const string Number = "1.0.0";
    internal const string Channel = "Beta";
    internal const int Build = 17;
    internal const string Technical = "1.0.0-beta.17";
    internal static string Display => $"Version {Number}  ·  {Channel}  ·  Build B.{Build}";
}
