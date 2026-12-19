namespace RequestManagement.LabelPrinter.Services;

public static class ApplicationVersion
{
    public static Version Current =>
        typeof(App).Assembly.GetName().Version is { } version
            ? new Version(version.Major, version.Minor, Math.Max(version.Build, 0))
            : new Version(1, 0, 0);

    public static string Display => $"Версия {Current.ToString(3)}";
}
