using System.IO;
using System.Text;
using GTR.Input;
using GTR.Vehicles;
using GTR.Weather;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GTR.EditorTools.Cars
{
    /// <summary>
    /// Drives every car through scripted tests on a flat plane, without entering Play mode:
    /// 0-100 and 0-200 km/h, top speed, 100-0 braking (dry and on a soaked track), a steady-state
    /// circle (dry and wet) and a lane change.
    /// Writes a table to Logs/driving_tests.txt. From the command line:
    ///   Unity -batchmode -nographics -quit -projectPath . -executeMethod GTR.EditorTools.Cars.DrivingTests.RunBatch
    /// </summary>
    public static class DrivingTests
    {
        private const float Dt = 1f / VehicleController.PhysicsRate;

        private class ScriptedInput : IDriverInput
        {
            public float Steer { get; set; }
            public float Throttle { get; set; }
            public float Brake { get; set; }
            public bool Handbrake { get; set; }
            public bool ShiftUpPressed => false;
            public bool ShiftDownPressed => false;

            public void Set(float throttle, float brake, float steer)
            {
                Throttle = throttle;
                Brake = brake;
                Steer = steer;
            }
        }

        private class Result
        {
            public float ZeroTo100 = -1f, ZeroTo200 = -1f, QuarterMile = -1f, TopSpeed;
            public float Brake100 = -1f, Brake100Wet = -1f;
            public float CircleLateralG, CircleBodySlip, CircleWetG;
            public float LaneChangeSlip, LaneChangeSettled;
            public bool Flipped, NaN;
            public string Notes = string.Empty;
        }

        [MenuItem("GTR/Cars/Run Driving Tests", priority = 10)]
        public static void RunMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string report = Run();
            Debug.Log(report);
        }

        public static void RunBatch()
        {
            string report = Run();
            Debug.Log(report);
        }

        public static string Run()
        {
            // New scene first: opening a scene unloads unused assets, which would include
            // specs we'd just loaded.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CarCatalog catalog = CarCatalogBuilder.Build();

            // Not "Ground": Surface treats that name as grass.
            var ground = new GameObject("Test Tarmac");
            var box = ground.AddComponent<BoxCollider>();
            box.size = new Vector3(60000f, 1f, 60000f);
            box.center = new Vector3(0f, -0.5f, 0f);

            SimulationMode previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;

            var report = new StringBuilder();
            report.AppendLine("GTR driving tests (flat tarmac, ABS + TCS + auto gearbox, no stability control)");
            report.AppendLine();
            report.AppendLine($"{"Car",-28} {"0-100",6} {"0-200",6} {"400m",6} {"Vmax",6} {"target",6} {"100-0",6} {"wet",6} {"circle",7} {"wet",5} {"slip",5} {"lane",5}  notes");
            report.AppendLine($"{"",-28} {"s",6} {"s",6} {"s",6} {"km/h",6} {"km/h",6} {"m",6} {"m",6} {"g",7} {"g",5} {"deg",5} {"deg",5}");

            try
            {
                foreach (CarSpec spec in catalog.Cars)
                {
                    Result r = TestCar(spec);
                    report.AppendLine(
                        $"{spec.DisplayName,-28} {Fmt(r.ZeroTo100),6} {Fmt(r.ZeroTo200),6} {Fmt(r.QuarterMile),6} {r.TopSpeed,6:0} {spec.topSpeedKmh,6:0} " +
                        $"{Fmt(r.Brake100),6} {Fmt(r.Brake100Wet),6} {r.CircleLateralG,7:0.00} {r.CircleWetG,5:0.00} {r.CircleBodySlip,5:0.0} {r.LaneChangeSlip,5:0.0}  " +
                        (r.Flipped ? "FLIPPED " : "") + (r.NaN ? "NaN " : "") + r.Notes);
                }
            }
            finally
            {
                Physics.simulationMode = previousMode;
                TrackConditions.Reset();
            }

            string text = report.ToString();
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "driving_tests.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            return text + $"\n(written to {path})";
        }

        private static string Fmt(float seconds) => seconds < 0f ? "  -" : seconds.ToString("0.0");

        private static Result TestCar(CarSpec spec)
        {
            var result = new Result();
            var input = new ScriptedInput();
            var assists = new DrivingAssists { abs = true, tractionControl = true, stabilityControl = false, automaticGearbox = true };
            Vector3 start = new Vector3(0f, 0.05f, -25000f);
            VehicleController car = CarFactory.Build(spec, start, Quaternion.identity, false, assists);
            car.SetInput(input);

            try
            {
                // --- Settle on the springs
                input.Set(0f, 0f, 0f);
                Run(car, 1.5f, result);

                // --- Straight-line acceleration and top speed
                float t = 0f, lastCheckSpeed = 0f, lastCheckTime = 0f;
                Vector3 origin = car.transform.position;
                input.Set(1f, 0f, 0f);
                while (t < 180f)
                {
                    Step(car, result);
                    t += Dt;
                    float kmh = car.SpeedKmh;
                    result.TopSpeed = Mathf.Max(result.TopSpeed, kmh);
                    if (result.ZeroTo100 < 0f && kmh >= 100f) result.ZeroTo100 = t;
                    if (result.ZeroTo200 < 0f && kmh >= 200f) result.ZeroTo200 = t;
                    if (result.QuarterMile < 0f && Vector3.Distance(origin, car.transform.position) >= 402.3f) result.QuarterMile = t;
                    if (t - lastCheckTime >= 4f)
                    {
                        if (kmh - lastCheckSpeed < 0.3f && t > 20f) break;
                        lastCheckSpeed = kmh;
                        lastCheckTime = t;
                    }
                    if (result.Flipped || result.NaN) break;
                }

                // --- Braking from 100 km/h, dry and on a soaked track
                result.Brake100 = BrakeFrom100(car, input, start, result, 0f);
                result.Brake100Wet = BrakeFrom100(car, input, start, result, 1f);

                // --- Steady circle at about 80 km/h with 60% steering (near the grip limit)
                result.CircleWetG = Circle(car, input, start, result, 1f, out _);
                result.CircleLateralG = Circle(car, input, start, result, 0f, out float circleSlip);
                result.CircleBodySlip = circleSlip;
                if (circleSlip > 25f) result.Notes += "spins on circle ";

                // --- Lane change at 120 km/h
                car.Teleport(start, Quaternion.identity);
                if (DriveTo(car, input, 120f, 40f, result))
                {
                    float maxSlip = 0f;
                    for (float lt = 0f; lt < 5f; lt += Dt)
                    {
                        float steer = lt < 0.7f ? 0.5f : lt < 1.4f ? -0.5f : 0f;
                        input.Set(0.4f, 0f, steer);
                        Step(car, result);
                        maxSlip = Mathf.Max(maxSlip, BodySlip(car));
                    }
                    result.LaneChangeSlip = maxSlip;
                    result.LaneChangeSettled = BodySlip(car);
                    if (result.LaneChangeSettled > 5f) result.Notes += "lane change unsettled ";
                }
            }
            finally
            {
                TrackConditions.Reset();
                Object.DestroyImmediate(car.gameObject);
            }
            return result;
        }

        /// <summary>Stopping distance from 100 km/h with the road at a wetness, or -1.</summary>
        private static float BrakeFrom100(VehicleController car, ScriptedInput input, Vector3 start, Result result, float wetness)
        {
            TrackConditions.Wetness = wetness;
            try
            {
                car.Teleport(start, Quaternion.identity);
                input.Set(1f, 0f, 0f);
                if (!DriveTo(car, input, 100f, 40f, result)) return -1f;
                input.Set(0f, 1f, 0f);
                Vector3 brakeStart = car.transform.position;
                float bt = 0f;
                while (car.SpeedKmh > 0.5f && bt < 15f) { Step(car, result); bt += Dt; }
                return Vector3.Distance(brakeStart, car.transform.position);
            }
            finally
            {
                TrackConditions.Wetness = 0f;
            }
        }

        /// <summary>Average lateral g on a steady circle at about 80 km/h with 60% steering.</summary>
        private static float Circle(VehicleController car, ScriptedInput input, Vector3 start, Result result, float wetness, out float bodySlip)
        {
            bodySlip = 0f;
            TrackConditions.Wetness = wetness;
            try
            {
                car.Teleport(start, Quaternion.identity);
                if (!DriveTo(car, input, 80f, 40f, result)) return 0f;
                {
                    float lateral = 0f, slip = 0f;
                    int samples = 0;
                    for (float ct = 0f; ct < 8f; ct += Dt)
                    {
                        float throttle = Mathf.Clamp(0.2f + (80f - car.SpeedKmh) * 0.03f, 0f, 0.6f);
                        input.Set(throttle, 0f, 0.6f);
                        Step(car, result);
                        if (ct > 4f)
                        {
                            Rigidbody body = car.Body;
                            float yaw = Vector3.Dot(body.angularVelocity, car.transform.up);
                            lateral += Mathf.Abs(yaw * body.linearVelocity.magnitude) / 9.81f;
                            slip = Mathf.Max(slip, BodySlip(car));
                            samples++;
                        }
                    }
                    bodySlip = slip;
                    return samples > 0 ? lateral / samples : 0f;
                }
            }
            finally
            {
                TrackConditions.Wetness = 0f;
            }
        }

        /// <summary>Full throttle until the target speed. False if it never got there.</summary>
        private static bool DriveTo(VehicleController car, ScriptedInput input, float kmh, float timeout, Result result)
        {
            input.Set(0f, 0f, 0f);
            Run(car, 0.5f, result);
            input.Set(1f, 0f, 0f);
            for (float t = 0f; t < timeout; t += Dt)
            {
                Step(car, result);
                if (car.SpeedKmh >= kmh) return true;
                if (result.Flipped || result.NaN) return false;
            }
            result.Notes += $"never reached {kmh:0} ";
            return false;
        }

        private static void Run(VehicleController car, float seconds, Result result)
        {
            for (float t = 0f; t < seconds; t += Dt) Step(car, result);
        }

        private static void Step(VehicleController car, Result result)
        {
            car.Step(Dt);
            Physics.Simulate(Dt);
            Vector3 p = car.transform.position;
            if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z)) result.NaN = true;
            if (car.transform.up.y < 0.3f) result.Flipped = true;
        }

        private static float BodySlip(VehicleController car)
        {
            Vector3 v = car.Body.linearVelocity;
            float forward = Vector3.Dot(v, car.transform.forward);
            float side = Vector3.Dot(v, car.transform.right);
            if (v.magnitude < 3f) return 0f;
            return Mathf.Abs(Mathf.Atan2(side, Mathf.Abs(forward)) * Mathf.Rad2Deg);
        }
    }
}
