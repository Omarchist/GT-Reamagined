using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GTR.AI;
using GTR.EditorTools.Cars;
using GTR.EditorTools.Tracks;
using GTR.Race;
using GTR.Tracks;
using GTR.Vehicles;
using GTR.Weather;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GTR.EditorTools.AI
{
    /// <summary>
    /// Lets AI drivers lap the real track scenes without entering Play mode, stepping physics by
    /// hand, and writes what happened to Logs/ai_tests.txt:
    ///  - the default car at every difficulty on every track (lap times, offs, resets),
    ///  - every car at Hard on Copperleaf Hills GP (lap time against the line's estimate),
    ///  - a full field of eight from the grid on Copperleaf Hills GP (finishing order, resets),
    ///  - the default car at every difficulty on a soaked GP (wet lap times against dry, offs).
    /// From the command line:
    ///   Unity -batchmode -nographics -quit -projectPath . -executeMethod GTR.EditorTools.AI.AITests.RunBatch [-gtrQuick]
    /// </summary>
    public static class AITests
    {
        private const float Dt = 1f / VehicleController.PhysicsRate;

        private class Runner
        {
            public VehicleController Car;
            public AIDriver Driver;
            public LapTimer Laps;
            public int Resets;
            public int Offs;
            public bool Off;
            public float MaxMiss;
            public float Clock;
            // Where things go wrong: the latest state (updated every step) and a log of offs and resets.
            public string LastState = "";
            public bool Airborne, Tipped;
            public float AirTime;
            public readonly List<string> Events = new List<string>();
            public readonly List<float> LapTimes = new List<float>();
        }

        [MenuItem("GTR/AI/Run AI Tests", priority = 0)]
        public static void RunMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log(Run(false));
        }

        public static void RunBatch()
        {
            string[] args = Environment.GetCommandLineArgs();
            bool quick = Array.IndexOf(args, "-gtrQuick") >= 0;
            int only = Array.IndexOf(args, "-gtrTrack");
            _onlyTrack = only >= 0 && only + 1 < args.Length ? args[only + 1] : null;
            try { Debug.Log(Run(quick)); }
            finally { _onlyTrack = null; }
        }

        /// <summary>With -gtrTrack &lt;text&gt;: only scenes whose name contains it (section 1 and 3 only).</summary>
        private static string _onlyTrack;

        /// <summary>
        /// With -gtrProfile a-b: the height of the first collider hit straight down at sideways
        /// offsets -13..13 m (and its name's first letter) at centreline points a..b of each
        /// filtered track, relative to the centreline point, to find bumps, steps and gaps.
        /// </summary>
        private static void AppendProfiles(StringBuilder report, string scene)
        {
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-gtrProfile");
            if (at < 0 || at + 1 >= args.Length) return;
            string[] range = args[at + 1].Split('-');
            if (range.Length != 2 || !int.TryParse(range[0], out int from) || !int.TryParse(range[1], out int to)) return;
            TrackInfo track = OpenTrack(scene, out _);
            if (track == null) return;
            report.AppendLine($"Cross-sections of {track.DisplayName} (height above the centreline point; R road, V verge, K kerb, B barrier, G ground; bank = rise per m to the right)");
            var line = new StringBuilder();
            for (int i = from; i <= to && i < track.Centreline.Length; i++)
            {
                Vector3 c = track.Centreline[i];
                Vector3 right = track.RightAt(i);
                line.Clear();
                line.Append($"{i,4} bank {track.BankAt(i):0.000}:");
                for (int lat = -13; lat <= 13; lat++)
                {
                    Vector3 o = c + right * lat + Vector3.up * 20f;
                    if (Physics.Raycast(o, Vector3.down, out RaycastHit h, 60f, ~0, QueryTriggerInteraction.Ignore))
                        line.Append($" {h.point.y - c.y,5:0.00}{h.collider.name[0]}");
                    else line.Append("     -  ");
                }
                report.AppendLine(line.ToString());
            }
            report.AppendLine();
        }

        private static void AppendEvents(StringBuilder report, Runner r, string label)
        {
            if (r.Events.Count == 0) return;
            report.AppendLine($"    {label}:");
            for (int i = 0; i < r.Events.Count && i < 8; i++) report.AppendLine("      " + r.Events[i]);
        }

        public static string Run(bool quick)
        {
            var report = new StringBuilder();
            report.AppendLine("GTR AI tests (physics stepped by hand at 120 Hz; AI uses ABS, TCS, ESC and the auto gearbox)");
            report.AppendLine();

            List<string> scenes = TrackScenes();
            if (!string.IsNullOrEmpty(_onlyTrack)) scenes = scenes.FindAll(sc => sc.Contains(_onlyTrack));
            if (scenes.Count == 0) return "GTR: no track scenes. Run GTR > Build Main Menu first.";
            string gp = scenes.Find(s => s.EndsWith("_GP.unity")) ?? scenes[0];

            SimulationMode previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                // 1. Default car, every difficulty, every track.
                report.AppendLine("1. Default car at each difficulty (2 laps; lap 2 is a flying lap)");
                report.AppendLine($"{"Track",-28} {"Level",-7} {"lap 1",9} {"lap 2",9} {"line est",9} {"offs",5} {"resets",6} {"max miss",8}");
                foreach (string scene in quick ? new List<string> { gp } : scenes)
                {
                    if (!string.IsNullOrEmpty(_onlyTrack)) AppendProfiles(report, scene);
                    foreach (AIDifficulty level in (AIDifficulty[])Enum.GetValues(typeof(AIDifficulty)))
                    {
                        TrackInfo track = OpenTrack(scene, out CarCatalog catalog);
                        CarSpec spec = catalog.Find(CarCatalog.DefaultCarId) ?? catalog.Cars[0];
                        Runner r = Spawn(track, spec, AISkill.For(level), RaceDirector.GridSlots(track, 1)[0], null, 1);
                        Simulate(track, new List<Runner> { r }, 2, 400f);
                        float estimate = Estimate(track, spec, AISkill.For(level));
                        report.AppendLine($"{track.DisplayName,-28} {level,-7} {Lap(r, 0),9} {Lap(r, 1),9} {LapTimer.Format(estimate),9} {r.Offs,5} {r.Resets,6} {r.MaxMiss,8:0.0}");
                        AppendEvents(report, r, $"{track.DisplayName} {level}");
                    }
                }
                report.AppendLine();

                if (!string.IsNullOrEmpty(_onlyTrack)) goto Field;

                // 2. Every car at Hard on the GP layout.
                report.AppendLine("2. Every car at Hard, Copperleaf Hills GP (flying lap)");
                report.AppendLine($"{"Car",-28} {"lap 2",9} {"line est",9} {"ratio",6} {"offs",5} {"resets",6}");
                {
                    float ratioSum = 0f;
                    int ratioCount = 0;
                    OpenTrack(gp, out CarCatalog first);
                    var ids = new List<string>();
                    foreach (CarSpec spec in first.Cars) ids.Add(spec.id);
                    foreach (string id in ids)
                    {
                        if (quick && id != CarCatalog.DefaultCarId) continue;
                        TrackInfo track = OpenTrack(gp, out CarCatalog catalog);
                        CarSpec live = catalog.Find(id);
                        Runner r = Spawn(track, live, AISkill.For(AIDifficulty.Hard), RaceDirector.GridSlots(track, 1)[0], null, 2);
                        Simulate(track, new List<Runner> { r }, 2, 400f);
                        float estimate = Estimate(track, live, AISkill.For(AIDifficulty.Hard));
                        string ratio = "  -";
                        if (r.LapTimes.Count > 1 && estimate > 0f)
                        {
                            float k = r.LapTimes[1] / estimate;
                            ratio = k.ToString("0.000");
                            ratioSum += k;
                            ratioCount++;
                        }
                        report.AppendLine($"{live.DisplayName,-28} {Lap(r, 1),9} {LapTimer.Format(estimate),9} {ratio,6} {r.Offs,5} {r.Resets,6}");
                    }
                    if (ratioCount > 0)
                        report.AppendLine($"Average flying lap / line estimate: {ratioSum / ratioCount:0.000} " +
                                          $"(race weekends assume {SessionDirector.DefaultPaceFactor:0.000} for AI laps worked out before anyone has set a time)");
                }
                report.AppendLine();

                // 3. Full field from the grid: Copperleaf GP, and (full run) one layout of every other venue,
                // including the banked oval.
                Field:;
                var fieldScenes = string.IsNullOrEmpty(_onlyTrack) ? new List<string> { gp } : new List<string>();
                if (!quick)
                    foreach (string scene in scenes)
                        if (scene.EndsWith("SaltwindBay_GP.unity") || scene.Contains("RedMesaSpeedway_")) fieldScenes.Add(scene);
                foreach (string fieldScene in fieldScenes)
                {
                    TrackInfo track = OpenTrack(fieldScene, out CarCatalog catalog);
                    report.AppendLine($"3. Eight cars at Medium from the grid, {track.DisplayName}, 2 laps");
                    CarSpec player = catalog.Find(CarCatalog.DefaultCarId) ?? catalog.Cars[0];
                    var random = new System.Random(1998);
                    List<CarSpec> field = RaceDirector.PickField(catalog, player, FieldChoice.Similar, 8, track, random);
                    List<Pose> grid = RaceDirector.GridSlots(track, field.Count);
                    var traffic = new List<VehicleController>();
                    var runners = new List<Runner>();
                    AISkill skill = AISkill.For(AIDifficulty.Medium);
                    for (int i = 0; i < field.Count; i++)
                    {
                        Runner r = Spawn(track, field[i], skill.Varied(random), grid[i], traffic, 10 + i);
                        runners.Add(r);
                    }
                    Simulate(track, runners, 2, 500f);
                    // Finishers by total time, then the rest by distance covered.
                    float Total(Runner r) { float t = 0f; foreach (float lap in r.LapTimes) t += lap; return t; }
                    runners.Sort((a, b) =>
                    {
                        bool fa = a.Laps.LapsCompleted >= 2, fb = b.Laps.LapsCompleted >= 2;
                        if (fa != fb) return fa ? -1 : 1;
                        return fa ? Total(a).CompareTo(Total(b)) : b.Laps.RaceDistance.CompareTo(a.Laps.RaceDistance);
                    });
                    report.AppendLine($"{"Pos",3} {"Car",-28} {"laps",4} {"total",9} {"best",9} {"offs",5} {"resets",6}");
                    for (int i = 0; i < runners.Count; i++)
                    {
                        Runner r = runners[i];
                        float total = 0f, best = 0f;
                        foreach (float t in r.LapTimes) { total += t; best = best <= 0f ? t : Mathf.Min(best, t); }
                        report.AppendLine($"{i + 1,3} {r.Car.Spec.DisplayName,-28} {r.Laps.LapsCompleted,4} {LapTimer.Format(total),9} {LapTimer.Format(best),9} {r.Offs,5} {r.Resets,6}");
                    }
                    foreach (Runner r in runners) AppendEvents(report, r, r.Car.Spec.DisplayName);
                    report.AppendLine();
                }

                if (!string.IsNullOrEmpty(_onlyTrack)) goto Done;

                // 4. In the wet.
                report.AppendLine("4. Default car at each difficulty on a soaked Copperleaf Hills GP (heavy rain, 2 laps)");
                report.AppendLine($"{"Level",-7} {"lap 2",9} {"line est",9} {"dry est",9} {"offs",5} {"resets",6} {"max miss",8}");
                foreach (AIDifficulty level in (AIDifficulty[])Enum.GetValues(typeof(AIDifficulty)))
                {
                    TrackInfo track = OpenTrack(gp, out CarCatalog catalog);
                    CarSpec spec = catalog.Find(CarCatalog.DefaultCarId) ?? catalog.Cars[0];
                    float dry = Estimate(track, spec, AISkill.For(level));
                    TrackConditions.Wetness = 1f;
                    TrackConditions.Rain = 1f;
                    Runner r = Spawn(track, spec, AISkill.For(level), RaceDirector.GridSlots(track, 1)[0], null, 3);
                    Simulate(track, new List<Runner> { r }, 2, 500f);
                    float wet = Estimate(track, spec, AISkill.For(level), TrackConditions.RacingGripFactor());
                    TrackConditions.Reset();
                    report.AppendLine($"{level,-7} {Lap(r, 1),9} {LapTimer.Format(wet),9} {LapTimer.Format(dry),9} {r.Offs,5} {r.Resets,6} {r.MaxMiss,8:0.0}");
                }
                Done:;
            }
            finally
            {
                Physics.simulationMode = previousMode;
                TrackConditions.Reset();
            }

            string text = report.ToString();
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "ai_tests.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            return text + $"\n(written to {path})";
        }

        private static string Lap(Runner r, int i) => i < r.LapTimes.Count ? LapTimer.Format(r.LapTimes[i]) : "  -";

        private static float Estimate(TrackInfo track, CarSpec spec, AISkill skill, float trackGrip = 1f)
        {
            RacingLine line = RacingLine.For(track);
            trackGrip = Mathf.Round(trackGrip * 50f) / 50f;
            float[] v = line.SpeedProfile(spec, skill.grip * trackGrip, skill.braking * trackGrip);
            float time = 0f;
            for (int i = 0; i < line.Count; i++) time += line.SegmentLength[i] / Mathf.Max(1f, 0.5f * (v[i] + v[(i + 1) % line.Count]));
            return time;
        }

        private static List<string> TrackScenes()
        {
            var scenes = new List<string>();
            string dir = CircuitBuilder.ScenesDir;
            if (!Directory.Exists(dir))
            {
                Circuits.BuildAll();
            }
            if (Directory.Exists(dir))
                foreach (string file in Directory.GetFiles(dir, "*.unity")) scenes.Add(file.Replace('\\', '/'));
            scenes.Sort(StringComparer.Ordinal);
            string oval = TestSceneBuilder.Root + "/Scenes/TestTrack.unity";
            if (File.Exists(oval)) scenes.Add(oval);
            return scenes;
        }

        /// <summary>Opens a track scene fresh (unsaved changes discarded) and removes the placed player car.</summary>
        private static TrackInfo OpenTrack(string scenePath, out CarCatalog catalog)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            // Load the catalog after opening the scene: opening unloads unused assets.
            catalog = CarCatalogBuilder.EnsureCatalog();
            foreach (VehicleController placed in UnityEngine.Object.FindObjectsByType<VehicleController>())
                UnityEngine.Object.DestroyImmediate(placed.gameObject);
            Physics.SyncTransforms();
            return UnityEngine.Object.FindAnyObjectByType<TrackInfo>();
        }

        private static Runner Spawn(TrackInfo track, CarSpec spec, AISkill skill, Pose slot, List<VehicleController> traffic, int seed)
        {
            var assists = new DrivingAssists { abs = true, tractionControl = true, stabilityControl = true, automaticGearbox = true };
            VehicleController car = CarFactory.Build(spec, slot.position, slot.rotation, false, assists);
            var r = new Runner { Car = car };
            r.Driver = car.gameObject.AddComponent<AIDriver>();
            r.Driver.ManualStep = true;
            r.Driver.Setup(car, track, skill, traffic, seed);
            r.Driver.ResetToTrack += _ =>
            {
                r.Resets++;
                r.Laps.Invalidate();
                r.Events.Add($"reset t={r.Clock:0.0}s, just before: {r.LastState}");
            };
            r.Laps = car.gameObject.AddComponent<LapTimer>();
            r.Laps.Clock = () => r.Clock;
            r.Laps.Begin(track, car.transform, null);
            r.Laps.ArmRaceStart(0f);
            r.Laps.LapCompleted += (time, valid, best) => r.LapTimes.Add(time);
            traffic?.Add(car);
            return r;
        }

        private static void Simulate(TrackInfo track, List<Runner> runners, int laps, float timeout)
        {
            // Settle on the springs, held on the brakes.
            foreach (Runner r in runners) r.Car.Held = true;
            for (float t = 0f; t < 1f; t += Dt) Step(runners);
            foreach (Runner r in runners)
            {
                r.Car.Held = false;
                r.Clock = 0f; // the race starts now
            }

            RacingLine line = RacingLine.For(track);
            for (float t = 0f; t < timeout; t += Dt)
            {
                Step(runners);
                bool done = true;
                foreach (Runner r in runners)
                {
                    float miss = Mathf.Abs(r.Laps.Lateral - line.Offset[Mathf.Max(0, r.Driver.LineIndex)]);
                    r.MaxMiss = Mathf.Max(r.MaxMiss, miss);
                    bool off = Mathf.Abs(r.Laps.Lateral) > track.RoadHalfWidth + 0.8f;
                    r.LastState = Describe(r, track, line);
                    int grounded = 0;
                    foreach (VehicleController.Wheel w in r.Car.Wheels) if (w.Grounded) grounded++;
                    r.AirTime = grounded == 0 ? r.AirTime + Dt : 0f;
                    bool airborne = r.AirTime > 0.15f, tipped = r.Car.transform.up.y < 0.75f;
                    if (airborne && !r.Airborne) r.Events.Add($"air   t={r.Clock:0.0}s {r.LastState}");
                    if (tipped && !r.Tipped) r.Events.Add($"tilt  t={r.Clock:0.0}s {r.LastState}");
                    r.Airborne = airborne;
                    r.Tipped = tipped;
                    if (off && !r.Off)
                    {
                        r.Offs++;
                        r.Events.Add($"off   t={r.Clock:0.0}s {r.LastState}");
                    }
                    r.Off = off;
                    if (r.Laps.LapsCompleted < laps) done = false;
                }
                if (done) break;
            }
        }

        private static string Describe(Runner r, TrackInfo track, RacingLine line)
        {
            int i = Mathf.Max(0, r.Driver.LineIndex);
            Vector3 p = r.Car.Body.position;
            string under = "nothing below";
            float nearest = float.MaxValue;
            foreach (RaycastHit h in Physics.RaycastAll(p + Vector3.up * 3f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(r.Car.transform) || h.distance >= nearest) continue;
                nearest = h.distance;
                under = $"{h.collider.name} {p.y - h.point.y:0.00}m below";
            }
            int grounded = 0;
            foreach (VehicleController.Wheel w in r.Car.Wheels) if (w.Grounded) grounded++;
            return $"d={r.Laps.DistanceIntoLap:0}m idx={i} v={r.Car.Velocity.magnitude * 3.6f:0}km/h lat={r.Laps.Lateral:0.0} line={line.Offset[i]:0.0} " +
                   $"bank={track.BankAt(i):0.000} k={line.Curvature[i] * 1000f:0.0}/km up={r.Car.transform.up.y:0.00} wheels={grounded} " +
                   $"pos=({p.x:0},{p.y:0.0},{p.z:0}) under={under}";
        }

        private static void Step(List<Runner> runners)
        {
            foreach (Runner r in runners)
            {
                r.Clock += Dt;
                r.Driver.Think(Dt);
                r.Car.Step(Dt);
            }
            Physics.Simulate(Dt);
            foreach (Runner r in runners) r.Laps.Tick();
        }
    }
}
