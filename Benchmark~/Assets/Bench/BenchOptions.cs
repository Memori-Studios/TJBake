using System;
using System.Collections.Generic;
using System.Globalization;

namespace TJBakeBench
{
    /// <summary>The run's settings, read from the player's command line. Unity's own -screen-width/-screen-height set the resolution.</summary>
    public sealed class BenchOptions
    {
        // tjbake: the package's Entities host. gameobject: an entity per unit with a companion GameObject Animator, synced on
        // the main thread, the way the comparison video's baseline worked.
        public string Host = "tjbake";
        // ramp: find the most units that hold 60 fps. fixed: measure each of Counts.
        public string Mode = "ramp";
        public List<int> Counts = new() { 1000, 5000, 10000, 20000, 30000 };
        public bool Shadows = true;
        public bool ShadowPass = true;
        // > 0 overrides the URP asset's shadow distance (metres) for this run, e.g. to pull a distant crowd into the cascades.
        public float ShadowDistance;
        // True sets the shader global _UnitShadowOff = 1 (the old vertex-collapse path, for comparing against ShadowPass = false).
        public bool UnitShadowOff;
        public bool Ssao = true;
        // SSAO from depth alone, drawn after the opaques: URP then runs no pre-pass at all. A host's renderer setting.
        public bool SsaoAfterOpaque;
        public bool OutlinePass = true;
        public bool Move = true;
        // none: LOD0 only, as the video ran. auto: the bake's automatic LOD1 and LOD2. one: those, all drawn from the
        // unit's root entity (TJBakeEntityOptions.LodsOnRoot).
        public string Lod = "none";
        // The loader packs each bone into 2 texels instead of 3 (-bench-bones packed).
        public bool PackedBones;
        // Multiplies the screen's resolution through URP's render scale: 1.25 on a 3072x1728 screen renders 3840x2160.
        public float RenderScale = 1f;
        public int Max = 80000;
        public float TargetMs = 1000f / 60f;
        public string Out = "";
        public string Label = "";
        // When set, a 1280x720 PNG of the first measured step is saved here, drawn off screen so it works minimized too.
        public string Shot = "";

        public static BenchOptions FromCommandLine() => Parse(Environment.GetCommandLineArgs());

        public static BenchOptions Parse(string[] args)
        {
            var o = new BenchOptions();
            for (int i = 0; i < args.Length; i++)
            {
                string key = args[i];
                if (!key.StartsWith("-bench-", StringComparison.Ordinal)) continue;
                string value = i + 1 < args.Length && !args[i + 1].StartsWith("-bench-", StringComparison.Ordinal) ? args[i + 1] : "";
                switch (key)
                {
                    case "-bench-host": o.Host = value.ToLowerInvariant(); break;
                    case "-bench-mode": o.Mode = value.ToLowerInvariant(); break;
                    case "-bench-counts":
                        o.Counts.Clear();
                        foreach (string part in value.Split(',', StringSplitOptions.RemoveEmptyEntries)) o.Counts.Add(int.Parse(part, CultureInfo.InvariantCulture));
                        break;
                    case "-bench-shadows": o.Shadows = On(value); break;
                    case "-bench-shadowpass": o.ShadowPass = On(value); break;
                    case "-bench-shadowdist": o.ShadowDistance = float.Parse(value, CultureInfo.InvariantCulture); break;
                    case "-bench-unitshadowoff": o.UnitShadowOff = string.IsNullOrEmpty(value) || On(value); break;
                    case "-bench-ssao": o.Ssao = On(value); o.SsaoAfterOpaque = value == "afteropaque"; break;
                    case "-bench-outlinepass": o.OutlinePass = On(value); break;
                    case "-bench-still": o.Move = false; break;
                    case "-bench-lod": o.Lod = value.ToLowerInvariant(); break;
                    case "-bench-bones": o.PackedBones = value.ToLowerInvariant() == "packed"; break;
                    case "-bench-renderscale": o.RenderScale = float.Parse(value, CultureInfo.InvariantCulture); break;
                    case "-bench-max": o.Max = int.Parse(value, CultureInfo.InvariantCulture); break;
                    case "-bench-out": o.Out = value; break;
                    case "-bench-label": o.Label = value; break;
                    case "-bench-shot": o.Shot = value; break;
                }
            }
            return o;
        }

        private static bool On(string value) => value != "off" && value != "0" && value != "false";

        public string Describe() =>
            $"host={Host} lod={Lod} shadows={OnOff(Shadows)} shadowpass={OnOff(ShadowPass)} ssao={SsaoName} outlinepass={OnOff(OutlinePass)} move={OnOff(Move)} bones={(PackedBones ? "packed" : "matrix")}"
            + (ShadowDistance > 0f ? $" shadowdist={ShadowDistance.ToString("0.#", CultureInfo.InvariantCulture)}" : "")
            + (UnitShadowOff ? " unitshadowoff=on" : "");

        public string SsaoName => SsaoAfterOpaque ? "afteropaque" : OnOff(Ssao);

        private static string OnOff(bool b) => b ? "on" : "off";
    }
}
