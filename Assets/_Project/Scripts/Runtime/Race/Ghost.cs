using System;
using System.Collections.Generic;
using System.IO;
using GTR.Vehicles;
using UnityEngine;

namespace GTR.Race
{
    /// <summary>
    /// A recorded lap: the car's position and rotation sampled through the lap, timed from the
    /// start line. Saved per track and car under Application.persistentDataPath/Ghosts.
    /// </summary>
    public sealed class GhostLap
    {
        private const int FileVersion = 1;
        public const float SampleInterval = 1f / 30f;

        public string CarId;
        public float LapTime;
        public readonly List<float> Times = new List<float>();
        public readonly List<Vector3> Positions = new List<Vector3>();
        public readonly List<Quaternion> Rotations = new List<Quaternion>();

        public int Count => Times.Count;

        public void Clear()
        {
            Times.Clear();
            Positions.Clear();
            Rotations.Clear();
        }

        public void Add(float time, Vector3 position, Quaternion rotation)
        {
            Times.Add(time);
            Positions.Add(position);
            Rotations.Add(rotation);
        }

        public GhostLap Copy(float lapTime)
        {
            var copy = new GhostLap { CarId = CarId, LapTime = lapTime };
            copy.Times.AddRange(Times);
            copy.Positions.AddRange(Positions);
            copy.Rotations.AddRange(Rotations);
            return copy;
        }

        /// <summary>Pose at a time into the lap. False once the lap is over.</summary>
        public bool Sample(float time, ref int cursor, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            int n = Times.Count;
            if (n < 2 || time < 0f || time > Times[n - 1]) return false;

            cursor = Mathf.Clamp(cursor, 0, n - 2);
            while (cursor > 0 && Times[cursor] > time) cursor--;
            while (cursor < n - 2 && Times[cursor + 1] < time) cursor++;

            float span = Times[cursor + 1] - Times[cursor];
            float t = span > 1e-5f ? Mathf.Clamp01((time - Times[cursor]) / span) : 0f;
            position = Vector3.Lerp(Positions[cursor], Positions[cursor + 1], t);
            rotation = Quaternion.Slerp(Rotations[cursor], Rotations[cursor + 1], t);
            return true;
        }

        // ------------------------------------------------------------ files

        public static string PathFor(string trackName, string carId)
        {
            string name = $"{trackName}_{carId}";
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Replace(' ', '_');
            return Path.Combine(Application.persistentDataPath, "Ghosts", name + ".ghost");
        }

        public void Save(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using var writer = new BinaryWriter(File.Create(path));
                writer.Write(FileVersion);
                writer.Write(CarId ?? string.Empty);
                writer.Write(LapTime);
                writer.Write(Count);
                for (int i = 0; i < Count; i++)
                {
                    writer.Write(Times[i]);
                    Vector3 p = Positions[i];
                    writer.Write(p.x); writer.Write(p.y); writer.Write(p.z);
                    Quaternion q = Rotations[i];
                    writer.Write(q.x); writer.Write(q.y); writer.Write(q.z); writer.Write(q.w);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"GTR: couldn't save ghost to {path}: {e.Message}");
            }
        }

        public static GhostLap Load(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                using var reader = new BinaryReader(File.OpenRead(path));
                if (reader.ReadInt32() != FileVersion) return null;
                var lap = new GhostLap { CarId = reader.ReadString(), LapTime = reader.ReadSingle() };
                int count = reader.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    float time = reader.ReadSingle();
                    var p = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    var q = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    lap.Add(time, p, q);
                }
                return lap;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"GTR: couldn't read ghost {path}: {e.Message}");
                return null;
            }
        }
    }

    /// <summary>
    /// Time Trial: records every lap the player drives, keeps the best clean one as the ghost (and
    /// saves it), and replays the ghost alongside the player from the start line.
    /// </summary>
    public class GhostRunner : MonoBehaviour
    {
        private LapTimer _laps;
        private Rigidbody _body;
        private string _path;
        private GhostLap _recording;
        private GhostLap _best;
        private GameObject _ghost;
        private int _cursor;

        public GhostLap Best => _best;
        public bool Visible { get; set; } = true;
        /// <summary>The ghost's car, or null when there is no ghost yet.</summary>
        public Transform GhostCar => _ghost != null ? _ghost.transform : null;

        public void Begin(LapTimer laps, VehicleController car, string trackName)
        {
            _laps = laps;
            _body = car.Body;
            _path = GhostLap.PathFor(trackName, car.Spec.id);
            _recording = new GhostLap { CarId = car.Spec.id };
            _best = GhostLap.Load(_path);
            if (_best != null && _best.CarId != car.Spec.id) _best = null;

            _ghost = BuildGhostCar(car.Spec);
            if (_ghost != null) _ghost.SetActive(false);

            _laps.LapStarted += OnLapStarted;
            _laps.LapCompleted += OnLapCompleted;
        }

        private void OnDestroy()
        {
            if (_laps == null) return;
            _laps.LapStarted -= OnLapStarted;
            _laps.LapCompleted -= OnLapCompleted;
        }

        private void OnLapCompleted(float time, bool valid, bool newBest)
        {
            if (!valid || _recording.Count < 10) return;
            // Close the recording on the line, so the ghost finishes exactly as the lap did.
            _recording.Add(time, _body.position, _body.rotation);
            if (_best == null || time < _best.LapTime)
            {
                _best = _recording.Copy(time);
                _best.Save(_path);
            }
        }

        private void OnLapStarted()
        {
            _recording.Clear();
            _cursor = 0;
            _recording.Add(0f, _body.position, _body.rotation);
        }

        private void FixedUpdate()
        {
            if (_laps == null || !_laps.LapRunning) return;
            float t = _laps.CurrentLapTime;
            int n = _recording.Count;
            if (n == 0 || t - _recording.Times[n - 1] >= GhostLap.SampleInterval)
                _recording.Add(t, _body.position, _body.rotation);
        }

        private void LateUpdate()
        {
            if (_ghost == null) return;
            bool show = false;
            if (Visible && _best != null && _laps != null && _laps.LapRunning
                && _best.Sample(_laps.CurrentLapTime, ref _cursor, out Vector3 position, out Quaternion rotation))
            {
                _ghost.transform.SetPositionAndRotation(position, rotation);
                show = true;
            }
            if (_ghost.activeSelf != show) _ghost.SetActive(show);
        }

        /// <summary>A see-through copy of the car's model with no physics.</summary>
        public static GameObject BuildGhostCar(CarSpec spec)
        {
            if (spec == null || spec.model == null) return null;
            GameObject ghost = Instantiate(spec.model);
            ghost.name = "Ghost";
            foreach (Collider c in ghost.GetComponentsInChildren<Collider>()) Destroy(c);

            Material template = Resources.Load<Material>(CarFactory.GhostMaterialResource);
            foreach (Renderer renderer in ghost.GetComponentsInChildren<Renderer>())
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (template == null) continue;
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var m = new Material(template);
                    Material source = materials[i];
                    if (source != null && source.HasProperty("_BaseMap") && m.HasProperty("_BaseMap"))
                        m.SetTexture("_BaseMap", source.GetTexture("_BaseMap"));
                    materials[i] = m;
                }
                renderer.sharedMaterials = materials;
            }
            return ghost;
        }
    }
}
