using System.IO;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Hearth.Voxels.EditorTools
{
    /// <summary>
    /// One click for each kind of build (Aconchego menu):
    /// - Final: the game as it is played, nothing for debugging (the "Aconchego Final" build
    ///   profile: no development build, no profiler, no deep profiling, no code coverage).
    ///   Into Builds/Final.
    /// - Desenvolvimento: a development build the profiler can attach to when asked (Window >
    ///   Analysis > Profiler, then pick the player), without connecting by itself, deep profiling
    ///   or code coverage, which slow the game many times over. Into Builds/Dev.
    /// Each opens the folder when done. The same profiles are in File > Build Profiles.
    /// </summary>
    public static class BuildMenu
    {
        const string Profiles = "Assets/Settings/Build Profiles/";

        [MenuItem("Aconchego/Gerar build final")]
        static void Final() => Build("Aconchego Final", "Builds/Final", run: false);

        [MenuItem("Aconchego/Gerar e abrir build final")]
        static void FinalAndRun() => Build("Aconchego Final", "Builds/Final", run: true);

        [MenuItem("Aconchego/Gerar build de desenvolvimento")]
        static void Development() => Build("Aconchego Desenvolvimento", "Builds/Dev", run: false);

        [MenuItem("Aconchego/Gerar e abrir build de desenvolvimento")]
        static void DevelopmentAndRun() => Build("Aconchego Desenvolvimento", "Builds/Dev", run: true);

        /// <summary>
        /// For the command line (-executeMethod Hearth.Voxels.EditorTools.BuildMenu.BuildFinalFromCommandLine,
        /// Tools/build/gerar-exe.ps1): into the folder after -aconchegoOut if given; quits with 1 if the
        /// build fails, so a script can tell.
        /// </summary>
        public static void BuildFinalFromCommandLine() =>
            EditorApplication.Exit(Build("Aconchego Final", OutFolder("Builds/Final"), run: false) ? 0 : 1);

        public static void BuildDevFromCommandLine() =>
            EditorApplication.Exit(Build("Aconchego Desenvolvimento", OutFolder("Builds/Dev"), run: false) ? 0 : 1);

        static string OutFolder(string fallback)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-aconchegoOut") return args[i + 1];
            return fallback;
        }

        /// <summary>
        /// The interface's panel settings as an asset in Resources (Client/Resources/HearthPanel):
        /// made by the editor, which fills in the ICU data the text fields need (a panel made in
        /// code has none, and typed text does not show). The game loads it and copies it.
        /// </summary>
        [MenuItem("Aconchego/Recriar o painel da interface")]
        public static void CreatePanelSettings()
        {
            const string path = "Assets/Game/Client/Resources/HearthPanel.asset";
            var existing = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(path);
            if (existing != null) AssetDatabase.DeleteAsset(path);
            var settings = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
            settings.themeStyleSheet = Resources.Load<UnityEngine.UIElements.ThemeStyleSheet>("HearthTheme");
            settings.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1600, 900);
            settings.match = 0.5f;
            settings.sortingOrder = 10;
            AssetDatabase.CreateAsset(settings, path);
            AssetDatabase.SaveAssets();
            Debug.Log("[Panel] " + path);
        }

        static bool Build(string profileName, string folder, bool run)
        {
            var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(Profiles + profileName + ".asset");
            if (profile == null)
            {
                Debug.LogError($"[Build] Perfil de build não encontrado: {Profiles}{profileName}.asset");
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog("Build", $"Perfil de build não encontrado: {Profiles}{profileName}.asset", "OK");
                return false;
            }
            string exe = Path.Combine(folder, "Aconchego.exe");
            var options = new BuildPlayerWithProfileOptions
            {
                buildProfile = profile,
                locationPathName = exe,
                options = run ? BuildOptions.AutoRunPlayer : BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[Build] {profileName}: {summary.totalSize / (1024 * 1024)} MB em {summary.totalTime.TotalSeconds:0} s -> {Path.GetFullPath(exe)}");
                if (!run && !Application.isBatchMode) EditorUtility.RevealInFinder(Path.GetFullPath(exe));
                return true;
            }
            Debug.LogError($"[Build] {profileName}: {summary.result}, {summary.totalErrors} erros (veja o Console).");
            return false;
        }
    }
}
