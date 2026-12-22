// The one place for the app version. The release workflow checks that the git tag matches it.
using System.Reflection;

[assembly: AssemblyTitle("MissionScripting Manager")]
[assembly: AssemblyProduct("MissionScripting Manager")]
[assembly: AssemblyCompany("blitzkneisser")]
[assembly: AssemblyCopyright("Copyright (c) 2026 blitzkneisser, MIT License")]
[assembly: AssemblyVersion(MissionScriptingManager.AppInfo.Version + ".0")]
[assembly: AssemblyFileVersion(MissionScriptingManager.AppInfo.Version + ".0")]
[assembly: AssemblyInformationalVersion(MissionScriptingManager.AppInfo.Version)]

namespace MissionScriptingManager
{
    public static class AppInfo
    {
        public const string Version = "1.3.0";
        public const string Repo = "blitzkneisser/dcs-missionscripting-manager";
        public const string ManifestUrl = "https://github.com/" + Repo + "/releases/latest/download/manifest.json";
        public const string BlocksApiUrl = "https://api.github.com/repos/" + Repo + "/contents/blocks?ref=main";
    }
}
