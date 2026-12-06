using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TJBakeBench
{
    /// <summary>
    /// Runs one benchmark and quits. Ramp mode grows the crowd until the median frame takes longer than 1/60 s, then
    /// steps back and climbs in finer steps; the last count that held is the result (N60). Fixed mode measures a list of
    /// counts. Every measured step is a CSV row.
    /// </summary>
    public sealed class BenchRunner : MonoBehaviour
    {
        public const string BakeFolder = "TJBakeBench";
        private const float SettleSeconds = 1.5f;
        private const float SampleSeconds = 2f;
        private const int MinSampleFrames = 30;
        // Coarse steps grow by half each time from 500; fine steps cut the last coarse gap in eight.
        private const int CoarseStart = 500;
        private const float CoarseGrowth = 1.5f;
        private const int FineSlices = 8;
        private const int MinFineStep = 50;

        private BenchOptions _options;
        private IBenchCrowd _crowd;
        private Camera _camera;
        private Light _sun;
        private Transform _ground;
        private string _csvPath;
        private string _build = "";
        private float _savedShadowDistance = -1f;
        private readonly FrameTiming[] _timing = new FrameTiming[1];

        private void Start()
        {
            _options = BenchOptions.FromCommandLine();
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Application.runInBackground = true;
            string buildFile = Path.Combine(Application.streamingAssetsPath, BakeFolder, "build.txt");
            if (File.Exists(buildFile)) _build = File.ReadAllText(buildFile).Trim();
            _csvPath = string.IsNullOrEmpty(_options.Out) ? Path.Combine(Application.persistentDataPath, "results.csv") : _options.Out;

            BuildScene();
            ApplyRenderOptions();
            World.DefaultGameObjectInjectionWorld.EntityManager.CreateSingleton(new BenchMove { Enabled = _options.Move });
            _crowd = _options.Host switch
            {
                "gameobject" => new GameObjectCrowd(Resources.Load<GameObject>("FigureGameObject")),
                _ => new TJBakeCrowd(Path.Combine(Application.streamingAssetsPath, BakeFolder, _options.Lod == "none" ? "Figure" : "FigureLod"), _options.OutlinePass, _options.ShadowPass, _options.Lod == "one", _options.PackedBones),
            };
            // The CSV has no column for it and a player built before the switch ignores it, so the label says it took.
            if (_crowd is TJBakeCrowd { BonesPacked: true }) _options.Label = (_options.Label + " bones=packed").Trim();
            Debug.Log($"[bench] {_options.Describe()} screen={Screen.width}x{Screen.height} scale={_options.RenderScale} out={_csvPath}");
            StartCoroutine(_options.Mode == "fixed" ? Fixed() : Ramp());
        }

        private void LateUpdate() => _crowd?.LateTick();

        private void OnDestroy()
        {
            if (_savedShadowDistance >= 0f && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                urp.shadowDistance = _savedShadowDistance;
            if (_options != null && _options.UnitShadowOff) Shader.SetGlobalFloat("_UnitShadowOff", 0f);
            _crowd?.Dispose();
        }

        #region Runs
        private IEnumerator Ramp()
        {
            int count = CoarseStart, step = 0, lastGood = 0, firstBad = int.MaxValue;
            bool fine = false;
            while (count <= _options.Max)
            {
                var result = new Sample();
                yield return Measure(count, fine ? "fine" : "coarse", result);
                bool held = result.MedianMs <= _options.TargetMs;
                if (held) lastGood = count;
                else firstBad = Math.Min(firstBad, count);

                if (!fine && held)
                {
                    count = RoundTo((int)(count * CoarseGrowth), MinFineStep);
                    continue;
                }
                if (!fine)
                {
                    fine = true;
                    step = Math.Max(MinFineStep, RoundTo((firstBad - lastGood) / FineSlices, MinFineStep));
                }
                else if (!held) break;
                count = lastGood + step;
                if (count >= firstBad) break;
            }
            WriteRow("result", lastGood, new Sample());
            Debug.Log($"[bench] N60 = {lastGood}");
            Quit();
        }

        private static int RoundTo(int value, int unit) => Math.Max(unit, (value + unit / 2) / unit * unit);

        private IEnumerator Fixed()
        {
            foreach (int count in _options.Counts)
                yield return Measure(count, "fixed", new Sample());
            Quit();
        }

        private IEnumerator Measure(int count, string phase, Sample result)
        {
            _crowd.Resize(count);
            Frame(count);
            float settleEnd = Time.realtimeSinceStartup + SettleSeconds;
            while (Time.realtimeSinceStartup < settleEnd) yield return null;

            var frames = new List<float>();
            var main = new List<float>();
            var render = new List<float>();
            var gpu = new List<float>();
            float sampleEnd = Time.realtimeSinceStartup + SampleSeconds;
            while (Time.realtimeSinceStartup < sampleEnd || frames.Count < MinSampleFrames)
            {
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000f);
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, _timing) > 0)
                {
                    main.Add((float)_timing[0].cpuMainThreadFrameTime);
                    render.Add((float)_timing[0].cpuRenderThreadFrameTime);
                    gpu.Add((float)_timing[0].gpuFrameTime);
                }
            }
            result.Frames = frames.Count;
            result.MedianMs = Percentile(frames, 0.5f);
            result.P90Ms = Percentile(frames, 0.9f);
            result.MainMs = Percentile(main, 0.5f);
            result.RenderMs = Percentile(render, 0.5f);
            result.GpuMs = Percentile(gpu, 0.5f);
            WriteRow(phase, count, result);
            if (!string.IsNullOrEmpty(_options.Shot)) { SaveShot(_options.Shot); _options.Shot = ""; }
            Debug.Log($"[bench] {phase} {count}: median {result.MedianMs:F2} ms, p90 {result.P90Ms:F2}, main {result.MainMs:F2}, render {result.RenderMs:F2}, gpu {result.GpuMs:F2}");
        }

        private sealed class Sample
        {
            public int Frames;
            public float MedianMs, P90Ms, MainMs, RenderMs, GpuMs;
        }

        private static float Percentile(List<float> values, float p)
        {
            if (values.Count == 0) return 0f;
            values.Sort();
            return values[Mathf.Clamp(Mathf.RoundToInt(p * (values.Count - 1)), 0, values.Count - 1)];
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
        #endregion

        #region Scene
        private void BuildScene()
        {
            var cameraObject = new GameObject("Camera");
            // TJBakeLodSystem measures from the main camera.
            cameraObject.tag = "MainCamera";
            _camera = cameraObject.AddComponent<Camera>();
            _camera.fieldOfView = 50f;
            cameraObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;

            var sunObject = new GameObject("Sun");
            _sun = sunObject.AddComponent<Light>();
            _sun.type = LightType.Directional;
            _sun.shadows = LightShadows.Soft;
            _sun.intensity = 1.2f;
            sunObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            _ground = GameObject.CreatePrimitive(PrimitiveType.Plane).transform;
            _ground.name = "Ground";
            _ground.GetComponent<MeshRenderer>().sharedMaterial = Resources.Load<Material>("Ground");
        }

        // Pulls the camera back so the whole crowd is in view, as the video's camera did; units shrink on screen as it grows.
        private void Frame(int count)
        {
            float extent = Mathf.Max(BenchLayout.Extent(count), 6f);
            float distance = extent * 0.75f / Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var pitch = Quaternion.Euler(50f, 0f, 0f);
            _camera.transform.SetPositionAndRotation(pitch * new Vector3(0f, 0f, -distance), pitch);
            _camera.nearClipPlane = Mathf.Max(0.3f, distance * 0.05f);
            _camera.farClipPlane = distance * 2f + extent;
            float plane = extent * 0.12f; // Unity's plane is 10 m a side
            _ground.localScale = new Vector3(plane, 1f, plane);
        }

        private void ApplyRenderOptions()
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.renderScale = _options.RenderScale;
                if (_options.ShadowDistance > 0f)
                {
                    _savedShadowDistance = urp.shadowDistance;
                    urp.shadowDistance = _options.ShadowDistance;
                }
            }
            Shader.SetGlobalFloat("_UnitShadowOff", _options.UnitShadowOff ? 1f : 0f);
            if (!_options.Shadows) _sun.shadows = LightShadows.None;
            foreach (ScriptableRendererFeature feature in Resources.FindObjectsOfTypeAll<ScriptableRendererFeature>())
            {
                if (feature.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                if (!_options.Ssao) feature.SetActive(false);
                else if (_options.SsaoAfterOpaque) SsaoFromDepthAfterOpaque(feature);
            }
        }

        // URP keeps the feature's settings internal, so they are set by name: Source 0 is Depth.
        private static void SsaoFromDepthAfterOpaque(ScriptableRendererFeature feature)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            object settings = feature.GetType().GetField("m_Settings", any)?.GetValue(feature);
            System.Reflection.FieldInfo source = settings?.GetType().GetField("Source", any), afterOpaque = settings?.GetType().GetField("AfterOpaque", any);
            if (source == null || afterOpaque == null) throw new InvalidOperationException("URP's SSAO settings have changed: no Source or AfterOpaque field.");
            source.SetValue(settings, Enum.ToObject(source.FieldType, 0));
            afterOpaque.SetValue(settings, true);
            feature.Create();
        }
        #endregion

        #region Output
        private void SaveShot(string path)
        {
            var target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
            RenderTexture previous = _camera.targetTexture;
            _camera.targetTexture = target;
            _camera.Render();
            _camera.targetTexture = previous;
            RenderTexture active = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            File.WriteAllBytes(path, image.EncodeToPNG());
            Destroy(image);
        }

        private void WriteRow(string phase, int count, Sample s)
        {
            bool header = !File.Exists(_csvPath);
            var sb = new StringBuilder();
            if (header) sb.AppendLine("utc,machine,gpu,cpu,api,screen,render,build,host,lod,shadows,ssao,outlinepass,move,verts,phase,count,frames,median_ms,p90_ms,cpu_main_ms,cpu_render_ms,gpu_ms,label");
            string Csv(string v) => "\"" + (v ?? "").Replace("\"", "'") + "\"";
            string F(float v) => v.ToString("F3", CultureInfo.InvariantCulture);
            string rowLabel = _options.Label ?? "";
            if (!_options.ShadowPass) rowLabel = string.IsNullOrEmpty(rowLabel) ? "shadowpass=off" : rowLabel + " shadowpass=off";
            if (_options.UnitShadowOff) rowLabel = string.IsNullOrEmpty(rowLabel) ? "unitshadowoff=on" : rowLabel + " unitshadowoff=on";
            if (_options.ShadowDistance > 0f)
            {
                string sd = "shadowdist=" + _options.ShadowDistance.ToString("0.#", CultureInfo.InvariantCulture);
                rowLabel = string.IsNullOrEmpty(rowLabel) ? sd : rowLabel + " " + sd;
            }
            sb.Append(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)).Append(',')
              .Append(Csv(SystemInfo.deviceName)).Append(',').Append(Csv(SystemInfo.graphicsDeviceName)).Append(',')
              .Append(Csv(SystemInfo.processorType)).Append(',').Append(Csv(SystemInfo.graphicsDeviceType.ToString())).Append(',')
              .Append(Screen.width).Append('x').Append(Screen.height).Append(',')
              .Append(Mathf.RoundToInt(Screen.width * _options.RenderScale)).Append('x').Append(Mathf.RoundToInt(Screen.height * _options.RenderScale)).Append(',')
              .Append(Csv(_build)).Append(',')
              .Append(_options.Host).Append(',').Append(_options.Lod).Append(',').Append(_options.Shadows ? "on" : "off").Append(',')
              .Append(_options.SsaoName).Append(',').Append(_options.OutlinePass ? "on" : "off").Append(',')
              .Append(_options.Move ? "on" : "off").Append(',').Append(_crowd?.VerticesPerUnit ?? 0).Append(',')
              .Append(phase).Append(',').Append(count).Append(',').Append(s.Frames).Append(',')
              .Append(F(s.MedianMs)).Append(',').Append(F(s.P90Ms)).Append(',').Append(F(s.MainMs)).Append(',')
              .Append(F(s.RenderMs)).Append(',').Append(F(s.GpuMs)).Append(',').Append(Csv(rowLabel)).AppendLine();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_csvPath)) ?? ".");
            File.AppendAllText(_csvPath, sb.ToString());
        }
        #endregion
    }
}
