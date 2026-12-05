using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;

[InitializeOnLoad]
static class VartcadeLocalBuild
{
    static VartcadeLocalBuild() => EditorApplication.delayCall += Build;
    static void Build()
    {
        string flag = "Library/VartcadeLocalBuild.once";
        if (!File.Exists(flag) || EditorApplication.isPlaying) return;
        File.Delete(flag);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray(),
            target=BuildTarget.StandaloneWindows64, options=BuildOptions.None,
            locationPathName="../Vartcade-QA-50988db/Vartcade.exe"
        });
        File.WriteAllText("Library/VartcadeLocalBuild.result",report.summary.result+" errors "+report.summary.totalErrors+" warnings "+report.summary.totalWarnings);
    }
}
