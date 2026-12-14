using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GTR.AI;
using GTR.EditorTools.Cars;
using GTR.EditorTools.Tracks;
using GTR.Race;
using GTR.Replays;
using GTR.Tracks;
using GTR.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GTR.EditorTools.Replay
{
    /// <summary>
    /// Checks replays without playing them, and writes Logs/replay_tests.txt:
    ///  1. the recording: finding a moment, blending between samples (and the clock past midnight),
    ///     trimming to the newest minutes, saving and loading a file, the list and deleting,
    ///  2. the race clock standing still while a replay of the race in progress is on,
    ///  3. two AI cars recorded lapping a real track with physics stepped by hand, then shown
    ///     from the recording (pose, speed, wheels) and handed back to physics exactly as they were,
    ///  4. the TV cameras on every track: how many, how many can see their stretch of road,
    ///     and that every point of the lap has one.
    ///   Unity -batchmode -nographics -quit -projectPath . -executeMethod GTR.EditorTools.Replay.ReplayTests.RunBatch
    /// </summary>
    public static class ReplayTests
    {
        private const float Dt = 1f / VehicleController.PhysicsRate;

        private static StringBuilder _report;
        private static int _passed, _failed;

        [MenuItem("GTR/Replays/Run Replay Tests", priority = 0)]
        public static void RunMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log(Run());
        }

        public static void RunBatch() => Debug.Log(Run());

        public static string Run()
        {
            _report = new StringBuilder();
            _passed = _failed = 0;
            _report.AppendLine("GTR replay tests");
            SimulationMode previousMode = Physics.simulationMode;
            try
            {
                CheckData();
                CheckClock();
                Physics.simulationMode = SimulationMode.Script;
                CheckRecordAndShow();
                CheckCameras();
            }
            catch (Exception e)
            {
                Check(false, $"exception: {e}");
            }
            finally
            {
                Physics.simulationMode = previousMode;
                GameClock.Reset();
                ReplayData.FolderOverride = null;
            }

            _report.AppendLine();
            _report.AppendLine($"REPLAY TESTS: {_passed} passed, {_failed} failed");
            string text = _report.ToString();
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "replay_tests.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            if (_failed > 0) Debug.LogError($"GTR: {_failed} replay test(s) failed, see {path}");
            return text;
        }

        private static void Check(bool ok, string what)
        {
            if (ok) _passed++; else _failed++;
            _report.AppendLine($"  {(ok ? "ok  " : "FAIL")}  {what}");
        }

        private static void Section(string title)
        {
            _report.AppendLine();
            _report.AppendLine(title);
        }

        // ------------------------------------------------------------ 1. data

        private static ReplayData Synthetic(float seconds)
        {
            var data = new ReplayData { TrackScene = "Test", TrackName = "Test Ring", Title = "QUICK RACE", TotalLaps = 3, Clock = ReplayClock.Race };
            data.AddCar("YOU", "car_a", true);
            data.AddCar("A. Varga", "car_b", false);
            int n = Mathf.RoundToInt(seconds * ReplayData.SampleRate);
            for (int i = 0; i <= n; i++)
            {
                float t = 100f + i / ReplayData.SampleRate;
                data.World.Add(new WorldFrame { Time = t, Clock = t - 100f, Hour = Mathf.Repeat(23.5f + (t - 100f) * 0.1f, 24f), Cloud = 0.2f, Rain = 0f, Wetness = 0f });
                for (int c = 0; c < 2; c++)
                {
                    data.Cars[c].Frames.Add(new CarFrame
                    {
                        Position = new Vector3((t - 100f) * 10f, 0f, c * 5f),
                        Rotation = Quaternion.Euler(0f, (t - 100f) * 10f, 0f),
                        Velocity = new Vector3(10f, 0f, 0f),
                        Drop = new Vector4(0.01f, 0.02f, 0.03f, 0.04f),
                        Gear = 3,
                        Brake = (byte)(i % 2 == 0 ? 255 : 0),
                        Place = (byte)(c + 1),
                        Lap = (byte)(i / 100),
                    });
                }
            }
            return data;
        }

        private static void CheckData()
        {
            Section("1. Recording, files");
            ReplayData data = Synthetic(20f);
            Check(Mathf.Abs(data.Duration - 20f) < 1e-3f, $"20 s at 30 Hz: {data.Count} frames, {data.Duration:0.000} s");

            int cursor = 0;
            int index = data.Locate(101.2345f, ref cursor, out float t);
            CarFrame f = data.CarAt(0, index, t);
            Check(Mathf.Abs(f.Position.x - 12.345f) < 1e-3f, $"blends between samples: x at 1.2345 s = {f.Position.x:0.0000} (12.345)");
            float yaw = f.Rotation.eulerAngles.y;
            Check(Mathf.Abs(Mathf.DeltaAngle(yaw, 12.345f)) < 0.01f, $"and the rotation: {yaw:0.000}° (12.345°)");
            Check(f.Gear == 3 && f.Place == 1, "gear and place come from the nearer sample");

            index = data.Locate(115f, ref cursor, out t);
            Check(Mathf.Abs(data.CarAt(1, index, t).Position.x - 150f) < 1e-3f, "a jump forward finds the right sample");
            index = data.Locate(100.5f, ref cursor, out t);
            Check(Mathf.Abs(data.CarAt(1, index, t).Position.x - 5f) < 1e-3f, "and a jump back");
            index = data.Locate(50f, ref cursor, out t);
            Check(index == 0 && t == 0f, "before the start: the first frame");
            index = data.Locate(500f, ref cursor, out t);
            Check(index == data.Count - 1, "after the end: the last frame");

            // The clock runs 23:30 → 01:30 over 20 s; halfway between 23:59 and 00:00 must be 23:59:30, not noon.
            var midnightA = new WorldFrame { Hour = 23.98f };
            var midnightB = new WorldFrame { Hour = 0.02f };
            float hour = WorldFrame.Lerp(midnightA, midnightB, 0.5f).Hour;
            Check(hour < 0.001f || hour > 23.999f, $"the clock blends across midnight: {hour:0.0000}");

            ReplayData trimmed = Synthetic(60f);
            trimmed.TrimTo(25f);
            Check(trimmed.Duration <= 25.001f && trimmed.Duration > 24.9f, $"trimmed to the newest 25 s: {trimmed.Duration:0.00} s");
            Check(trimmed.Cars[0].Frames.Count == trimmed.Count && trimmed.Cars[1].Frames.Count == trimmed.Count, "every car trimmed with it");
            Check(Mathf.Abs(trimmed.EndTime - 160f) < 1e-3f, "keeping the end");

            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "replay_tests"));
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            ReplayData.FolderOverride = folder;
            string path = data.Save();
            Check(path != null && File.Exists(path), $"saved: {(path != null ? Path.GetFileName(path) : "nothing")}, {(path != null ? new FileInfo(path).Length / 1024 : 0)} KB");
            ReplayData loaded = ReplayData.Load(path);
            bool same = loaded != null && loaded.Count == data.Count && loaded.Cars.Count == 2;
            if (same)
                for (int i = 0; i < data.Count && same; i += 37)
                    for (int c = 0; c < 2; c++)
                    {
                        CarFrame a = data.Cars[c].Frames[i], b = loaded.Cars[c].Frames[i];
                        same &= a.Position == b.Position && a.Rotation == b.Rotation && a.Drop == b.Drop && a.Brake == b.Brake && a.Lap == b.Lap;
                    }
            Check(same, "loads back the same frames");
            Check(loaded != null && loaded.TrackName == "Test Ring" && loaded.Title == "QUICK RACE" && loaded.TotalLaps == 3
                  && loaded.Cars[0].IsPlayer && loaded.Cars[1].Name == "A. Varga" && loaded.Cars[1].CarId == "car_b", "with its track, title, laps, names and cars");
            ReplayData header = ReplayData.Load(path, true);
            Check(header != null && header.Count == 0 && Mathf.Abs(header.Duration - 20f) < 1e-3f && header.CarCount == 2, "the header alone gives its length and cars");
            List<ReplayData> list = ReplayData.List();
            Check(list.Count == 1 && list[0].FilePath == path, $"listed: {list.Count}");
            Check(ReplayData.Delete(path) && ReplayData.List().Count == 0, "and deleted");
            File.WriteAllText(Path.Combine(folder, "broken" + ReplayData.Extension), "not a replay");
            Check(ReplayData.List().Count == 0, "a broken file isn't listed");
            ReplayData.FolderOverride = null;
            Directory.Delete(folder, true);
        }

        // ------------------------------------------------------------ 2. clock

        private static void CheckClock()
        {
            Section("2. Race clock");
            float fake = 10f;
            GameClock.Reset();
            GameClock.Source = () => fake;
            Check(Mathf.Approximately(GameClock.Now, 10f), "runs with game time");
            GameClock.Stop();
            fake = 25f;
            Check(Mathf.Approximately(GameClock.Now, 10f) && GameClock.Stopped, "stands still while a replay is on (15 s watched)");
            GameClock.Stop();
            GameClock.Resume();
            Check(Mathf.Approximately(GameClock.Now, 10f) && !GameClock.Stopped, "carries on from the same moment");
            fake = 30f;
            Check(Mathf.Approximately(GameClock.Now, 15f), "then runs again (5 s later: 15)");
            GameClock.Resume();
            Check(Mathf.Approximately(GameClock.Now, 15f), "resuming twice changes nothing");
            GameClock.Reset();
        }

        // ------------------------------------------------------------ 3. record and show

        private static void CheckRecordAndShow()
        {
            Section("3. Recording two AI cars and showing them again");
            List<string> scenes = TrackScenes();
            if (scenes.Count == 0) { Check(false, "no track scenes (GTR > Build Main Menu)"); return; }
            string scene = scenes.Find(s => s.EndsWith("_East.unity")) ?? scenes[0];
            TrackInfo track = OpenTrack(scene, out CarCatalog catalog);
            _report.AppendLine($"  on {track.DisplayName}");

            CarSpec spec = catalog.Find(CarCatalog.DefaultCarId) ?? catalog.Cars[0];
            List<Pose> grid = RaceDirector.GridSlots(track, 2);
            var traffic = new List<VehicleController>();
            var cars = new List<VehicleController>();
            var drivers = new List<AIDriver>();
            for (int i = 0; i < 2; i++)
            {
                var assists = new DrivingAssists { abs = true, tractionControl = true, stabilityControl = true, automaticGearbox = true };
                VehicleController car = CarFactory.Build(spec, grid[i].position, grid[i].rotation, false, assists);
                AIDriver driver = car.gameObject.AddComponent<AIDriver>();
                driver.ManualStep = true;
                driver.Setup(car, track, AISkill.For(AIDifficulty.Hard), traffic, 11 + i);
                traffic.Add(car);
                cars.Add(car);
                drivers.Add(driver);
            }

            float clock = 0f;
            GameClock.Reset();
            GameClock.Source = () => clock;
            var holder = new GameObject("Recorder");
            ReplayRecorder recorder = holder.AddComponent<ReplayRecorder>();
            var entries = new List<ReplayRecorder.Entry>();
            for (int i = 0; i < 2; i++)
            {
                int place = i + 1;
                entries.Add(new ReplayRecorder.Entry { Name = i == 0 ? "YOU" : "AI", Car = cars[i], IsPlayer = i == 0, Place = () => place, Laps = () => 0 });
            }
            var data = new ReplayData { TrackScene = Path.GetFileNameWithoutExtension(scene), TrackName = track.DisplayName, Title = "TEST", Clock = ReplayClock.Race };
            recorder.Begin(data, entries, null, () => clock);

            const float seconds = 20f;
            float nextSample = 1f / ReplayData.SampleRate;
            for (float t = 0f; t < seconds; t += Dt)
            {
                clock += Dt;
                for (int i = 0; i < 2; i++)
                {
                    drivers[i].Think(Dt);
                    cars[i].Step(Dt);
                }
                Physics.Simulate(Dt);
                if (clock + 1e-4f >= nextSample)
                {
                    recorder.Sample(clock);
                    nextSample += 1f / ReplayData.SampleRate;
                }
            }
            Check(Mathf.Abs(data.Duration - seconds) < 0.1f && data.Cars[0].Frames.Count == data.Count,
                $"{seconds:0} s recorded: {data.Count} frames for each car");
            float travelled = Vector3.Distance(data.Cars[0].Frames[0].Position, data.Cars[0].Frames[data.Count - 1].Position);
            Check(travelled > 100f, $"the car went somewhere: {travelled:0} m from the grid");

            // The live state to come back to.
            var before = new List<(Vector3 p, Quaternion r, Vector3 v, Vector3 w, float rpm)>();
            foreach (VehicleController car in cars)
                before.Add((car.Body.position, car.Body.rotation, car.Body.linearVelocity, car.Body.angularVelocity, car.EngineRpm));

            foreach (VehicleController car in cars) car.BeginReplay();
            Check(cars[0].Replaying && cars[0].Body.isKinematic, "the replay takes the cars out of physics");

            float worstPosition = 0f, worstAngle = 0f, worstSpeed = 0f, worstWheel = 0f;
            int cursor = 0;
            for (float at = 0.5f; at < seconds - 0.5f; at += 1.37f)
            {
                int index = data.Locate(data.StartTime + at, ref cursor, out float blend);
                for (int c = 0; c < 2; c++)
                {
                    CarFrame f = data.CarAt(c, index, blend);
                    VehicleController car = cars[c];
                    car.ShowReplayPose(f.Position, f.Rotation, f.Velocity, f.SteerLeft, f.SteerRight, f.Drop, f.OmegaFront, f.OmegaRear, f.Rpm, f.Gear, f.Brake / 255f, 1f / 30f);
                    worstPosition = Mathf.Max(worstPosition, Vector3.Distance(car.transform.position, f.Position));
                    worstAngle = Mathf.Max(worstAngle, Quaternion.Angle(car.transform.rotation, f.Rotation));
                    worstSpeed = Mathf.Max(worstSpeed, Mathf.Abs(car.SpeedKmh - Vector3.Dot(f.Velocity, f.Rotation * Vector3.forward) * 3.6f));
                    VehicleController.Wheel wheel = car.Wheels[0];
                    if (wheel.Visual != null)
                    {
                        Vector3 expected = car.transform.TransformPoint(wheel.LocalPosition - Vector3.up * f.Drop.x);
                        worstWheel = Mathf.Max(worstWheel, Vector3.Distance(wheel.Visual.position, expected));
                    }
                }
            }
            Check(worstPosition < 1e-3f && worstAngle < 0.05f, $"shown where they were recorded (worst {worstPosition * 1000f:0.00} mm, {worstAngle:0.000}°)");
            Check(worstSpeed < 0.1f, $"the speedometer reads the recorded speed (worst {worstSpeed:0.000} km/h off)");
            Check(worstWheel < 1e-3f, $"wheels hang as recorded (worst {worstWheel * 1000f:0.00} mm)");

            int last = data.Count - 1;
            CarFrame end = data.CarAt(0, last, 0f);
            Check(Vector3.Distance(end.Position, before[0].p) < 2f, $"the last frame is where the car is now ({Vector3.Distance(end.Position, before[0].p):0.00} m)");

            foreach (VehicleController car in cars) car.EndReplay();
            bool restored = true;
            for (int c = 0; c < 2; c++)
            {
                Rigidbody body = cars[c].Body;
                restored &= !body.isKinematic && !cars[c].Replaying
                            && Vector3.Distance(body.position, before[c].p) < 1e-4f
                            && Quaternion.Angle(body.rotation, before[c].r) < 1e-3f
                            && Vector3.Distance(body.linearVelocity, before[c].v) < 1e-4f
                            && Vector3.Distance(body.angularVelocity, before[c].w) < 1e-4f
                            && Mathf.Approximately(cars[c].EngineRpm, before[c].rpm);
            }
            Check(restored, "afterwards they're back in physics exactly as they were (place, speed, spin, revs)");

            float speedBefore = cars[0].SpeedKmh;
            for (float t = 0f; t < 2f; t += Dt)
            {
                for (int i = 0; i < 2; i++) { drivers[i].Think(Dt); cars[i].Step(Dt); }
                Physics.Simulate(Dt);
            }
            Check(cars[0].SpeedKmh > 20f, $"and drive on ({speedBefore:0} km/h, then {cars[0].SpeedKmh:0} km/h 2 s later)");

            UnityEngine.Object.DestroyImmediate(holder);
            GameClock.Reset();
        }

        // ------------------------------------------------------------ 4. cameras

        private static void CheckCameras()
        {
            Section("4. TV cameras");
            _report.AppendLine($"  {"Track",-28} {"cams",4} {"roofed",6} {"see road",8} {"see stretch",11} {"nearest",8} {"farthest",8}");
            foreach (string scene in TrackScenes())
            {
                TrackInfo track = OpenTrack(scene, out _);
                if (track == null || track.Centreline.Length < 8) continue;
                List<ReplayCamera.Spot> spots = ReplayCamera.BuildSpots(track);
                int roofed = 0, seeRoad = 0, stretchSeen = 0, stretchChecked = 0;
                float nearest = float.MaxValue, farthest = 0f;
                float gap = track.LoopLength / Mathf.Max(1, spots.Count);
                foreach (ReplayCamera.Spot s in spots)
                {
                    if (s.Covered) roofed++;
                    RaceDirector.PointAtDistance(track, s.Along, out Vector3 point, out _, out _);
                    if (ReplayCamera.Sees(s.Position, point + Vector3.up)) seeRoad++;
                    for (float d = -0.6f; d <= 0.41f; d += 0.2f)
                    {
                        RaceDirector.PointAtDistance(track, s.Along + d * gap, out Vector3 p, out _, out _);
                        stretchChecked++;
                        if (ReplayCamera.Sees(s.Position, p + Vector3.up * 0.8f)) stretchSeen++;
                    }
                    float flat = Vector2.Distance(new Vector2(s.Position.x, s.Position.z), new Vector2(point.x, point.z));
                    nearest = Mathf.Min(nearest, flat);
                    farthest = Mathf.Max(farthest, flat);
                }
                float roadShare = spots.Count > 0 ? (float)seeRoad / spots.Count : 0f;
                float stretchShare = stretchChecked > 0 ? (float)stretchSeen / stretchChecked : 0f;
                _report.AppendLine($"  {track.DisplayName,-28} {spots.Count,4} {roofed,6} {roadShare,8:P0} {stretchShare,11:P0} {nearest,7:0}m {farthest,7:0}m");
                Check(spots.Count >= 6, $"{track.DisplayName}: {spots.Count} cameras (one every {gap:0} m)");
                Check(roadShare >= 0.85f, $"{track.DisplayName}: {roadShare:P0} see the road in front of them");
                Check(stretchShare >= 0.7f, $"{track.DisplayName}: {stretchShare:P0} of their stretches in view (the next camera or the aerial view covers the rest)");

                // Every point of the lap has the camera whose stretch it's in.
                bool covered = true;
                for (float along = 0f; along < track.LoopLength; along += 5f)
                {
                    int i = ReplayCamera.SpotAt(spots, along, track.LoopLength);
                    float past = Mathf.Repeat(along - spots[i].Along + track.LoopLength * 0.5f, track.LoopLength) - track.LoopLength * 0.5f;
                    covered &= past >= -0.6f * gap - 0.01f && past <= 0.4f * gap + 0.01f;
                }
                Check(covered, $"{track.DisplayName}: every 5 m of the lap has its camera");
            }
        }

        // ------------------------------------------------------------ scenes

        private static List<string> TrackScenes()
        {
            var scenes = new List<string>();
            string dir = CircuitBuilder.ScenesDir;
            if (!Directory.Exists(dir)) CopperleafHills.BuildAll();
            if (Directory.Exists(dir))
                foreach (string file in Directory.GetFiles(dir, "*.unity")) scenes.Add(file.Replace('\\', '/'));
            scenes.Sort(StringComparer.Ordinal);
            string oval = TestSceneBuilder.Root + "/Scenes/TestTrack.unity";
            if (File.Exists(oval)) scenes.Add(oval);
            return scenes;
        }

        /// <summary>Opens a track scene fresh and removes the placed player car.</summary>
        private static TrackInfo OpenTrack(string scenePath, out CarCatalog catalog)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            catalog = CarCatalogBuilder.EnsureCatalog();
            foreach (VehicleController placed in UnityEngine.Object.FindObjectsByType<VehicleController>())
                UnityEngine.Object.DestroyImmediate(placed.gameObject);
            Physics.SyncTransforms();
            return UnityEngine.Object.FindAnyObjectByType<TrackInfo>();
        }
    }
}
