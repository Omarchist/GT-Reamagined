using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GTR.Cameras;
using GTR.Replays;
using GTR.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GTR.EditorTools.Cars
{
    /// <summary>
    /// Checks the car interiors (docs/INTERIORS.md) without playing, and writes Logs/cockpit_tests.txt:
    ///  1. every car's model has a cockpit: the driver's eye inside the car and on the right side for
    ///     its steering, the steering wheel and the interior (hidden until a camera is in the car), and
    ///     dials for revs and speed whose scales cover the car's redline and top speed,
    ///  2. the dials and the road can be seen from the eye: nothing of the cockpit sits between the
    ///     eye and the rev counter or speedometer, and the windscreen is clear straight ahead,
    ///  3. the needles and the steering wheel follow the car (a replay pose sets its revs, speed and
    ///     steering), turning the right way, and the interior shows only while someone looks,
    ///  4. the in-car cameras (driving and replay) sit at the eye and give the camera back as it was.
    ///   Unity -batchmode -nographics -quit -projectPath . -executeMethod GTR.EditorTools.Cars.CockpitTests.RunBatch
    /// </summary>
    public static class CockpitTests
    {
        private static StringBuilder _report;
        private static int _passed, _failed;

        [MenuItem("GTR/Cars/Run Cockpit Tests", priority = 31)]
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
            _report.AppendLine("GTR cockpit tests");
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                CarCatalog catalog = CarCatalogBuilder.EnsureCatalog();
                CheckModels(catalog);
                CheckSightlines(catalog);
                CheckLiveCockpit(catalog);
                CheckCameras(catalog);
            }
            catch (Exception e)
            {
                Check(false, $"exception: {e}");
            }

            _report.AppendLine();
            _report.AppendLine($"COCKPIT TESTS: {_passed} passed, {_failed} failed");
            string text = _report.ToString();
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "cockpit_tests.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            if (_failed > 0) Debug.LogError($"GTR: {_failed} cockpit test(s) failed, see {path}");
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

        // ------------------------------------------------------------ 1. models

        private static void CheckModels(CarCatalog catalog)
        {
            Section("1. Every car has a cockpit");
            foreach (CarSpec spec in catalog.Cars)
            {
                if (spec == null || spec.model == null) { Check(false, $"{spec?.id}: no model"); continue; }
                CarCockpit cockpit = spec.model.GetComponent<CarCockpit>();
                if (cockpit == null) { Check(false, $"{spec.id}: no CarCockpit on the model (reimport Art/Cars)"); continue; }
                CockpitData d = cockpit.Data;
                Bounds body = BodyBounds(spec.model);
                bool inside = body.Contains(d.eye) && d.eye.y < body.max.y - 0.08f;
                bool side = d.rhd ? d.eye.x > 0.2f : d.eye.x < -0.2f;
                Check(inside && side, $"{spec.id}: eye at ({d.eye.x:0.00}, {d.eye.y:0.00}, {d.eye.z:0.00}), {(d.rhd ? "right" : "left")}-hand drive, " +
                                      $"{body.max.y - d.eye.y:0.00} m under the roof");
                Transform wheel = cockpit.SteeringWheel;
                bool wheelOk = wheel != null && Vector3.Distance(wheel.localPosition, d.steeringHub) < 0.01f &&
                               d.steeringHub.z > d.eye.z + 0.3f && d.steeringHub.y < d.eye.y - 0.2f &&
                               Mathf.Abs(d.steeringHub.x - d.eye.x) < 0.02f && d.steeringAxis.z > 0.8f && d.steeringAxis.y < 0f;
                Check(wheelOk, $"{spec.id}: steering wheel in front of the driver, column pointing forward and down " +
                               $"(ratio {d.steeringRatio:0}:1)");
                bool hidden = true;
                foreach (string name in new[] { "Interior", "SteeringWheel" })
                {
                    Transform t = Find(spec.model.transform, name);
                    Renderer r = t != null ? t.GetComponent<Renderer>() : null;
                    hidden &= r != null && !r.enabled;
                }
                Check(hidden, $"{spec.id}: interior and wheel modelled and hidden until a camera is in the car");
                CockpitGauge rpm = Gauge(d, "rpm"), speed = Gauge(d, "speed");
                bool dials = rpm != null && speed != null;
                Check(dials && rpm.max >= spec.redlineRpm + 400f && speed.max >= spec.topSpeedKmh,
                      $"{spec.id}: {d.gauges.Length} dials; rev counter to {rpm?.max ?? 0:0} rpm (redline {spec.redlineRpm:0}), " +
                      $"speedometer to {speed?.max ?? 0:0} km/h (top speed {spec.topSpeedKmh:0})");
                bool facing = true;
                foreach (CockpitGauge g in d.gauges)
                    facing &= Vector3.Dot(g.normal.normalized, (d.eye - g.centre).normalized) > 0.95f && g.centre.z > d.eye.z + 0.4f;
                Check(facing, $"{spec.id}: every dial faces the driver");

                // Live mirrors (Phase 9): the glass faces the driver, the door mirrors are outside the
                // cabin either side and ahead of the eye, and each shows its own side of the view behind.
                CockpitMirror[] doors = d.doorMirrors ?? Array.Empty<CockpitMirror>();
                bool rear = d.mirrorSize.x > 0.05f && Vector3.Dot(d.mirrorNormal.normalized, (d.eye - d.mirrorCentre).normalized) > 0.3f;
                bool doorsOk = doors.Length == 2 && doors[0].centre.x < -0.6f && doors[1].centre.x > 0.6f;
                foreach (CockpitMirror m in doors)
                    doorsOk &= m.centre.z > d.eye.z + 0.2f && m.normal.z < -0.9f && m.size.x > 0.05f && m.size.y > 0.03f
                               && Mathf.Abs(m.centre.y - d.eye.y) < 0.45f;
                Check(rear && doorsOk, $"{spec.id}: rear-view mirror and two door mirrors face the driver " +
                                       $"(doors at x {(doors.Length > 0 ? doors[0].centre.x : 0f):0.00} / {(doors.Length > 1 ? doors[1].centre.x : 0f):0.00})");
            }
            Check(CarMirrors.U(20f) > 0.6f && CarMirrors.U(-20f) < 0.4f && Mathf.Abs(CarMirrors.U(0f) - 0.5f) < 1e-4f &&
                  CarMirrors.U(35f) < 1f && CarMirrors.V(-12f) >= -1e-4f,
                  "mirror view: the left mirror sees the right of the rear camera's picture (it faces backwards), all inside the picture");
        }

        private static CockpitGauge Gauge(CockpitData d, string kind)
        {
            foreach (CockpitGauge g in d.gauges) if (g.kind == kind) return g;
            return null;
        }

        /// <summary>The model's bodywork (Body and wheels), model space.</summary>
        private static Bounds BodyBounds(GameObject model)
        {
            Bounds bounds = new Bounds();
            bool any = false;
            foreach (MeshFilter f in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null || f.name == "Interior" || f.name == "SteeringWheel") continue;
                Bounds b = f.sharedMesh.bounds;
                b.center += f.transform.localPosition;
                if (!any) { bounds = b; any = true; }
                else bounds.Encapsulate(b);
            }
            return bounds;
        }

        private static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                Transform t = Find(c, name);
                if (t != null) return t;
            }
            return null;
        }

        // ------------------------------------------------------------ 2. sightlines

        private static void CheckSightlines(CarCatalog catalog)
        {
            Section("2. What the driver can see");
            foreach (CarSpec spec in catalog.Cars)
            {
                CarCockpit cockpit = spec != null && spec.model != null ? spec.model.GetComponent<CarCockpit>() : null;
                if (cockpit == null) continue;
                CockpitData d = cockpit.Data;
                var tris = new List<Vector3>();
                Collect(spec.model.transform, "Interior", tris);
                Collect(spec.model.transform, "SteeringWheel", tris);
                var blocked = new List<string>();
                int seen = 0;
                foreach (CockpitGauge g in d.gauges)
                {
                    // Aim a little up from the centre: the needle hub hides the very centre anyway.
                    Vector3 target = g.centre + g.up.normalized * (g.radius * 0.3f);
                    bool clear = Clear(tris, d.eye, target, 0.012f);
                    if (clear) seen++;
                    else if (g.kind == "rpm" || g.kind == "speed") blocked.Add(g.kind);
                }
                Check(blocked.Count == 0, $"{spec.id}: rev counter and speedometer in sight ({seen} of {d.gauges.Length} dials clear)" +
                                          (blocked.Count > 0 ? $"; blocked: {string.Join(", ", blocked)}" : ""));
                Vector3 ahead = d.eye + Quaternion.Euler(d.pitch, 0f, 0f) * Vector3.forward * 3f;
                Check(Clear(tris, d.eye, ahead, 0f), $"{spec.id}: the road ahead is in view");
            }
        }

        private static void Collect(Transform root, string name, List<Vector3> tris)
        {
            Transform t = Find(root, name);
            MeshFilter f = t != null ? t.GetComponent<MeshFilter>() : null;
            if (f == null || f.sharedMesh == null) return;
            Mesh m = f.sharedMesh;
            Vector3[] v = m.vertices;
            int[] idx = m.triangles;
            for (int i = 0; i < idx.Length; i++) tris.Add(t.localPosition + t.localRotation * v[idx[i]]);
        }

        /// <summary>No triangle crosses the line from a to b (stopping short of b by <paramref name="margin"/>).</summary>
        private static bool Clear(List<Vector3> tris, Vector3 a, Vector3 b, float margin)
        {
            Vector3 dir = b - a;
            float length = dir.magnitude - margin;
            dir.Normalize();
            for (int i = 0; i + 2 < tris.Count; i += 3)
                if (Hit(a, dir, tris[i], tris[i + 1], tris[i + 2], out float t) && t > 0.02f && t < length) return false;
            return true;
        }

        private static bool Hit(Vector3 o, Vector3 d, Vector3 v0, Vector3 v1, Vector3 v2, out float t)
        {
            t = 0f;
            Vector3 e1 = v1 - v0, e2 = v2 - v0;
            Vector3 p = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-9f) return false;
            float inv = 1f / det;
            Vector3 s = o - v0;
            float u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(d, q) * inv;
            if (v < 0f || u + v > 1f) return false;
            t = Vector3.Dot(e2, q) * inv;
            return true;
        }

        // ------------------------------------------------------------ 3. live cockpit

        private static VehicleController BuildCar(CarSpec spec)
        {
            VehicleController car = CarFactory.Build(spec, Vector3.zero, Quaternion.identity, false,
                new DrivingAssists { automaticGearbox = true });
            car.BeginReplay();
            return car;
        }

        private static void Pose(VehicleController car, float speedKmh, float rpm, float steer)
        {
            car.ShowReplayPose(Vector3.zero, Quaternion.identity, Vector3.forward * (speedKmh / 3.6f), steer, steer,
                Vector4.zero, speedKmh / 3.6f / 0.3f, speedKmh / 3.6f / 0.3f, rpm, 3, 0f, 0.02f);
        }

        private static void CheckLiveCockpit(CarCatalog catalog)
        {
            Section("3. Needles and steering wheel");
            foreach (CarSpec spec in catalog.Cars)
            {
                if (spec == null || spec.model == null || spec.model.GetComponent<CarCockpit>() == null) continue;
                VehicleController car = BuildCar(spec);
                CarCockpit cockpit = CarCockpit.Of(car);
                try
                {
                    CockpitData d = cockpit.Data;
                    object a = new object(), b = new object();
                    cockpit.SetViewed(a, true);
                    cockpit.SetViewed(b, true);
                    cockpit.SetViewed(a, false);
                    Transform gauges = cockpit.transform.Find("Gauges");
                    bool shown = AllEnabled(cockpit, true) && gauges != null && gauges.gameObject.activeSelf;

                    float rpmValue = Mathf.Min(spec.redlineRpm - 500f, 5000f), kmh = 108f, steer = 8f;
                    Pose(car, kmh, rpmValue, steer);
                    cockpit.UpdateCockpit(0f);
                    bool needles = true;
                    string worst = "";
                    foreach (CockpitGauge g in d.gauges)
                    {
                        if (g.kind != "rpm" && g.kind != "speed") continue;
                        Transform needle = gauges != null ? gauges.Find($"Needle {g.kind}") : null;
                        if (needle == null) { needles = false; worst = $"no {g.kind} needle"; continue; }
                        float value = g.kind == "rpm" ? rpmValue : kmh;
                        float angle = Mathf.Lerp(g.angleMin, g.angleMax, (value - g.min) / (g.max - g.min)) * Mathf.Deg2Rad;
                        Vector3 up = g.up.normalized, right = Vector3.Cross(up, -g.normal.normalized);
                        Vector3 expected = up * Mathf.Cos(angle) + right * Mathf.Sin(angle);
                        float error = Vector3.Angle(needle.localRotation * Vector3.up, expected);
                        if (error > 1f) { needles = false; worst = $"{g.kind} needle {error:0.0}° off"; }
                    }
                    Check(needles, $"{spec.id}: at {rpmValue:0} rpm and {kmh:0} km/h the needles point at the numbers{(needles ? "" : ": " + worst)}");

                    // Turning right turns the top of the wheel to the driver's right.
                    Vector3 axis = d.steeringAxis.normalized;
                    Vector3 top = Vector3.ProjectOnPlane(Vector3.up, axis).normalized;
                    Vector3 driverRight = Vector3.Cross(top, axis);
                    Vector3 moved = cockpit.SteeringWheel != null ? cockpit.SteeringWheel.localRotation * top : top;
                    float turned = Vector3.SignedAngle(top, moved, axis);
                    bool wheelOk = Vector3.Dot(moved, driverRight) > 0f && Mathf.Abs(Mathf.Abs(turned) - steer * d.steeringRatio) < 1f;
                    Check(wheelOk, $"{spec.id}: {steer:0}° of front-wheel steer to the right turns the wheel {cockpit.WheelAngle:0}° clockwise");

                    cockpit.SetViewed(b, false);
                    bool hidden = AllEnabled(cockpit, false) && (gauges == null || !gauges.gameObject.activeSelf);
                    Check(shown && hidden, $"{spec.id}: the interior shows while any camera is in the car, and hides after the last one leaves");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(car.gameObject);
                }
            }
        }

        private static bool AllEnabled(CarCockpit cockpit, bool enabled)
        {
            foreach (string name in new[] { "Interior", "SteeringWheel" })
            {
                Transform t = Find(cockpit.transform, name);
                Renderer r = t != null ? t.GetComponent<Renderer>() : null;
                if (r == null || r.enabled != enabled) return false;
            }
            return true;
        }

        // ------------------------------------------------------------ 4. cameras

        private static void CheckCameras(CarCatalog catalog)
        {
            Section("4. In-car cameras");
            CarSpec spec = catalog.Find(CarCatalog.DefaultCarId) ?? catalog.Cars[0];
            VehicleController car = BuildCar(spec);
            var camObject = new GameObject("Test Camera");
            try
            {
                Camera cam = camObject.AddComponent<Camera>();
                cam.fieldOfView = 60f;
                cam.nearClipPlane = 0.3f;
                CarCockpit cockpit = CarCockpit.Of(car);
                Pose(car, 0f, 1000f, 0f);

                ChaseCamera chase = camObject.AddComponent<ChaseCamera>();
                chase.Target = car.transform;
                chase.SetMode(ChaseCamera.Mode.Cockpit);
                bool atEye = Vector3.Distance(cam.transform.position, cockpit.EyePosition) < 0.01f &&
                             Quaternion.Angle(cam.transform.rotation, cockpit.EyeRotation) < 0.5f;
                Check(chase.CurrentMode == ChaseCamera.Mode.Cockpit && atEye && cockpit.Viewed &&
                      Mathf.Approximately(cam.nearClipPlane, CarCockpit.NearClip) && Mathf.Approximately(cam.fieldOfView, cockpit.Data.fov),
                      $"driving: the in-car view sits at the eye with a {CarCockpit.NearClip} m near plane and {cockpit.Data.fov:0}° lens");
                chase.SetMode(ChaseCamera.Mode.Chase);
                Check(!cockpit.Viewed && Mathf.Approximately(cam.nearClipPlane, 0.3f) && Mathf.Approximately(cam.fieldOfView, 60f),
                      "driving: back to the chase view, the interior hides and the lens is as it was");
                chase.SetMode(ChaseCamera.Mode.Hood);
                chase.Cycle();
                Check(chase.CurrentMode == ChaseCamera.Mode.Cockpit && cockpit.Viewed, "driving: the camera button goes from the hood view to the in-car view");
                chase.Cycle();
                Check(chase.CurrentMode == ChaseCamera.Mode.Chase && !cockpit.Viewed, "and from there round to the chase view");
                UnityEngine.Object.DestroyImmediate(chase);

                var replay = new ReplayCamera(cam, null, new Vector3(0f, 0.55f, 2.2f), new Vector3(0f, 1.25f, 0.6f));
                replay.CurrentMode = ReplayCamera.Mode.Cockpit;
                replay.Follow(car.transform, Vector3.zero, 0.02f, true);
                atEye = Vector3.Distance(cam.transform.position, cockpit.EyePosition) < 0.01f;
                Check(atEye && cockpit.Viewed && replay.Name == "IN CAR", "replays: the IN CAR camera sits at the eye");
                replay.Next(1);
                replay.ResetFov();
                replay.Follow(car.transform, Vector3.zero, 0.02f, true);
                Check(!cockpit.Viewed && Mathf.Approximately(cam.nearClipPlane, 0.3f), "replays: the next camera gets out of the car and puts the near plane back");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(camObject);
                UnityEngine.Object.DestroyImmediate(car.gameObject);
            }
        }
    }
}
