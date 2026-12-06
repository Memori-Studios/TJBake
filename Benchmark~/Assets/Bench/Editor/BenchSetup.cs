using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using MemoriStudios.TJBake.Editor;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace TJBakeBench.Editor
{
    /// <summary>
    /// Makes everything the benchmark needs from code: the figure (mesh, walk, controller, GameObject prefab), its two
    /// TJBake bakes (LOD0 only, and with automatic LODs), the scene and the player settings. Generated files go in
    /// Assets/Generated and StreamingAssets, which git ignores. Run from the menu or with -executeMethod.
    /// </summary>
    public static class BenchSetup
    {
        private const string Generated = "Assets/Generated";
        private const string ScenePath = Generated + "/Bench.unity";
        private const int DefaultVertices = 4000;

        [MenuItem("TJBake Bench/Set up")]
        public static void Setup()
        {
            RepairUrpSettings();
            int vertices = IntArg("-bench-verts", DefaultVertices);
            Directory.CreateDirectory(Generated + "/Resources");
            string bakeRoot = Path.Combine(Application.streamingAssetsPath, BenchRunner.BakeFolder);
            if (Directory.Exists(bakeRoot)) Directory.Delete(bakeRoot, true);
            Directory.CreateDirectory(bakeRoot);
            AssetDatabase.Refresh();

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Material material = MakeMaterial();
            Mesh mesh = BenchFigure.BuildMesh(vertices);
            Save(mesh, Generated + "/FigureBody.asset");
            GameObject rig = BenchFigure.BuildRig(mesh, material, out Transform[] bones);
            AnimationClip walk = BenchFigure.BuildWalk(rig.transform, bones);
            Save(walk, Generated + "/Walk.anim");
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPathWithClip(Generated + "/Figure.controller", walk);
            rig.AddComponent<Animator>().runtimeAnimatorController = controller;
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(rig, Generated + "/Resources/FigureGameObject.prefab");
            UnityEngine.Object.DestroyImmediate(rig);

            var report = new StringBuilder();
            report.Append(BakeProfile(prefab, walk, Path.Combine(bakeRoot, "Figure"), autoLods: false));
            report.Append(BakeProfile(prefab, walk, Path.Combine(bakeRoot, "FigureLod"), autoLods: true));
            File.WriteAllText(Path.Combine(bakeRoot, "build.txt"), BuildStamp(vertices));

            var runner = new GameObject("Bench");
            runner.AddComponent<BenchRunner>();
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
            ApplyPlayerSettings();
            AssetDatabase.Refresh();
            Debug.Log($"[bench] set up: {mesh.vertexCount} vertices, {BenchFigure.BoneCount} bones\n{report}");
        }

        [MenuItem("TJBake Bench/Build Windows player")]
        public static void Build()
        {
            Setup();
            string dir = StringArg("-bench-build-dir", Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Build", "Windows")));
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.Combine(dir, "TJBakeBench.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            BuildReport result = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[bench] build {result.summary.result}: {options.locationPathName}");
            if (Application.isBatchMode) EditorApplication.Exit(result.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        // A fresh clone imports Assets/Settings before URP's scripts compile, and the broken import sticks: URP then fails
        // to find its global settings at every start, and with them shader settings filtering, so URP Lit alone lists
        // about 72 billion variants at build. Reimporting the folder once scripts exist mends it.
        private static void RepairUrpSettings()
        {
            const string settings = "Assets/Settings/UniversalRenderPipelineGlobalSettings.asset";
            if (UnityEngine.Rendering.GraphicsSettings.GetSettingsForRenderPipeline<UnityEngine.Rendering.Universal.UniversalRenderPipeline>() != null
                && AssetDatabase.LoadMainAssetAtPath(settings) is UnityEngine.Rendering.RenderPipelineGlobalSettings) return;
            AssetDatabase.ImportAsset("Assets/Settings", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            var loaded = AssetDatabase.LoadMainAssetAtPath(settings) as UnityEngine.Rendering.RenderPipelineGlobalSettings;
            if (loaded != null) UnityEngine.Rendering.GraphicsSettings.RegisterRenderPipelineSettings<UnityEngine.Rendering.Universal.UniversalRenderPipeline>(loaded);
            Debug.Log($"[bench] reimported URP settings: global settings {(loaded != null ? "found" : "still missing")}");
        }

        private static string BakeProfile(GameObject prefab, AnimationClip walk, string folder, bool autoLods)
        {
            var profile = ScriptableObject.CreateInstance<TJBakeProfile>();
            try
            {
                profile.unitName = "Figure";
                profile.sourcePrefab = prefab;
                profile.outputFolder = folder;
                profile.frameRate = 30;
                profile.slots.Add(new TJBakeProfile.Slot { name = "idle", clip = walk, loop = true });
                TJBakeProfileBaker.FillEmptySlots(profile);
                if (autoLods)
                {
                    profile.autoLods = true;
                    profile.autoLodKeep = 0.3f;
                    profile.autoLodSwitch = 0.08f;
                    profile.autoLodKeepSeams = true;
                    profile.autoLod2Vertices = 500;
                    profile.autoLod2Switch = 0.025f;
                }
                return TJBakeProfileBaker.Bake(profile);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        private static Material MakeMaterial()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool light = (x / 8 + y / 8) % 2 == 0;
                texture.SetPixel(x, y, light ? new Color(0.55f, 0.62f, 0.45f) : new Color(0.35f, 0.4f, 0.3f));
            }
            string path = Generated + "/Checker.png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.isReadable = true;
            importer.SaveAndReimport();

            var ground = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Ground" };
            ground.SetColor("_BaseColor", new Color(0.42f, 0.4f, 0.36f));
            Save(ground, Generated + "/Resources/Ground.mat");
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Figure" };
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            Save(material, Generated + "/Figure.mat");
            return material;
        }

        private static void ApplyPlayerSettings()
        {
            PlayerSettings.productName = "TJBakeBench";
            PlayerSettings.companyName = "Memori Studios";
            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            EditorBuildSettings.RemoveConfigObject("com.unity.input.settings.actions");
            AssetDatabase.SaveAssets();
        }

        // What the CSV's build column says: the TJBake commit (dirty when the package has uncommitted changes), its version and the figure.
        private static string BuildStamp(int vertices)
        {
            // The package's own folder: build-bench.ps1 runs this project from a copy outside the repo.
            string root = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TJBakeSampler).Assembly).resolvedPath;
            string commit = Git(root, "rev-parse --short HEAD");
            bool dirty = Git(root, "status --porcelain -- . \":(exclude)Benchmark~\"").Length > 0;
            string version = JsonUtility.FromJson<PackageJson>(File.ReadAllText(Path.Combine(root, "package.json"))).version;
            return string.Format(CultureInfo.InvariantCulture, "tjbake {0} {1}{2} verts{3}", version, commit, dirty ? "-dirty" : "", vertices);
        }

        [Serializable]
        private sealed class PackageJson { public string version; }

        private static string Git(string dir, string args)
        {
            try
            {
                var info = new ProcessStartInfo("git", args) { WorkingDirectory = dir, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
                using Process p = Process.Start(info);
                string output = p.StandardOutput.ReadToEnd().Trim();
                p.WaitForExit();
                return output;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[bench] git {args}: {e.Message}");
                return "";
            }
        }

        private static void Save(UnityEngine.Object asset, string path)
        {
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset, path);
        }

        private static string StringArg(string name, string fallback)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return fallback;
        }

        private static int IntArg(string name, int fallback) =>
            int.TryParse(StringArg(name, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;
    }
}
