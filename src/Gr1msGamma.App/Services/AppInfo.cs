namespace Gr1msGamma.App.Services;

/// <summary>
/// The name users see. Internal identifiers (exe name, %LOCALAPPDATA%\Gr1msGamma, mutex/event names, the Run value and
/// the HTTP User-Agent) use the plain "Gr1msGamma", so nothing personal is sent to web services.
/// </summary>
public static class AppInfo
{
    public const string Name = "Gr1m's Gamma";

    public const string Publisher = "Gr1m";

    public const string RepositoryUrl = "https://github.com/Gr1m0305/Gr1ms-Gamma";

    public static string Version => typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
}
