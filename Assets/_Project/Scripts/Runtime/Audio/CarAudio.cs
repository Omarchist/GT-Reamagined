using GTR.Vehicles;
using UnityEngine;

namespace GTR.Audio
{
    /// <summary>
    /// A car's sounds: engine (three pitched loops crossfaded by rpm and throttle), turbo whistle
    /// and blow-off, tyre squeal, off-road rumble, wind, scrapes, impacts and gear changes.
    /// Added to every car by CarFactory. Works in replays too: there the throttle isn't recorded,
    /// so engine load is read from the rpm and speed changes, and tyre slip from the car's motion.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public class CarAudio : MonoBehaviour
    {
        private const float MinDistance = 7f, MaxDistance = 320f;

        private VehicleController _car;
        private CarSpec _spec;
        private AudioSource _low, _high, _off, _turbo, _squeal, _rumble, _wind, _scrape, _shots;
        private float _load, _boost, _lastRpm, _lastSpeed, _scrapeLevel, _lastImpact;
        private int _lastGear;
        private bool _ready;

        private void Start()
        {
            if (!GameAudio.Enabled) { enabled = false; return; }
            GameAudio.Ensure();
            _car = GetComponent<VehicleController>();
            _spec = _car.Spec;
            if (_spec == null) { enabled = false; return; }

            EngineSound.Set engine = EngineSound.For(_spec);
            _low = Loop("Engine low", engine.Low, 64);
            _high = Loop("Engine high", engine.High, 64);
            _off = Loop("Engine off", engine.Off, 72);
            if (_spec.turbo) _turbo = Loop("Turbo", EngineSound.Turbo, 110, false);
            _squeal = Loop("Tyres", EngineSound.Squeal, 90, false);
            _rumble = Loop("Off-road", EngineSound.Rumble, 120, false);
            _wind = Loop("Wind", EngineSound.Wind, 140, false);
            _scrape = Loop("Scrape", EngineSound.Scrape, 100, false);
            _shots = Source("One-shots", 80);

            // Start each car's loops at a different point so a grid doesn't phase.
            float offset = Random.value;
            _low.time = offset * engine.Low.length;
            _high.time = offset * engine.High.length;
            _off.time = offset * engine.Off.length;

            _lastRpm = _car.EngineRpm;
            _lastGear = _car.Gear;
            _ready = true;
        }

        private AudioSource Source(string name, int priority)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            AudioSource s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = MinDistance;
            s.maxDistance = MaxDistance;
            s.dopplerLevel = 0.5f;
            s.priority = priority;
            return s;
        }

        private AudioSource Loop(string name, AudioClip clip, int priority, bool play = true)
        {
            AudioSource s = Source(name, priority);
            s.clip = clip;
            s.loop = true;
            s.volume = 0f;
            if (play) s.Play();
            return s;
        }

        private void Update()
        {
            if (!_ready) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            float fx = GameAudio.Effects;
            float listenerDistance = Camera.main != null ? Vector3.Distance(Camera.main.transform.position, transform.position) : 50f;
            // Close to the camera (chase or in-car view) the car is heard "from inside": mostly 2D.
            float blend = Mathf.Lerp(0.25f, 1f, Mathf.InverseLerp(5f, 16f, listenerDistance));
            bool inside = listenerDistance < 3f && CarCockpit.AnyViewed;

            // ---- engine
            float rpm = _car.EngineRpm;
            float idle = Mathf.Max(400f, _spec.idleRpm), red = Mathf.Max(idle + 1000f, _spec.redlineRpm);
            float speed = _car.Velocity.magnitude;
            float targetLoad;
            if (_car.Replaying)
            {
                float rise = (rpm - _lastRpm) / dt;
                float accel = (speed - _lastSpeed) / dt;
                targetLoad = Mathf.Clamp01(0.45f + rise / 4000f + accel / 8f);
            }
            else
            {
                targetLoad = _car.Throttle;
            }
            if (_car.IsShifting) targetLoad = 0f;
            _load = Mathf.MoveTowards(_load, targetLoad, dt * 8f);

            float x = Mathf.InverseLerp(Mathf.Lerp(idle, red, 0.3f), Mathf.Lerp(idle, red, 0.62f), rpm);
            float wLow = Mathf.Cos(x * Mathf.PI * 0.5f), wHigh = Mathf.Sin(x * Mathf.PI * 0.5f);
            float level = fx * (0.45f + 0.55f * Mathf.InverseLerp(idle, red, rpm)) * (inside ? 1.1f : 1f);
            float on = 0.3f + 0.7f * _load;
            Set(_low, rpm / EngineSound.LowRpm, level * on * wLow * 0.9f, blend);
            Set(_high, rpm / EngineSound.HighRpm, level * on * wHigh, blend);
            Set(_off, rpm / EngineSound.OffRpm, level * (1f - _load) * 0.55f, blend);

            // ---- turbo
            if (_turbo != null)
            {
                float spool = _load * Mathf.Clamp01((rpm - Mathf.Lerp(idle, red, 0.3f)) / (0.4f * red));
                float before = _boost;
                _boost = Mathf.MoveTowards(_boost, spool, dt * (spool > _boost ? 0.9f : 3f));
                Play(_turbo, _boost * _boost * fx * 0.35f, 0.5f + 1.3f * _boost * Mathf.InverseLerp(idle, red, rpm), blend);
                if (before > 0.55f && targetLoad < 0.15f && _load < 0.5f && _boost < before)
                {
                    _shots.pitch = Random.Range(0.9f, 1.1f);
                    _shots.PlayOneShot(EngineSound.BlowOff, before * fx * 0.6f);
                    _boost = 0.2f;
                }
            }

            // ---- gear changes
            if (_car.Gear != _lastGear && _lastGear != 0 && _car.Gear != 0)
            {
                _shots.pitch = Random.Range(0.92f, 1.08f);
                _shots.PlayOneShot(EngineSound.Shift, fx * (inside ? 0.6f : 0.3f));
            }
            _lastGear = _car.Gear;

            // ---- tyres
            Vector3 v = _car.Velocity;
            float forward = Vector3.Dot(v, transform.forward);
            float lateral = Mathf.Abs(Vector3.Dot(v, transform.right));
            float latSlip = speed > 3f ? lateral / Mathf.Max(speed, 6f) : 0f;
            float longSlip = 0f, offRoad = 0f;
            int grounded = 0;
            float radius = _spec.wheelRadius > 0f ? _spec.wheelRadius : 0.32f;
            foreach (VehicleController.Wheel w in _car.Wheels)
            {
                if (!w.Grounded) continue;
                grounded++;
                float spin = w.Omega * radius;
                longSlip = Mathf.Max(longSlip, Mathf.Abs(spin - forward) / Mathf.Max(Mathf.Abs(forward), 4f));
                if (!_car.Replaying && w.GroundCollider != null && Surface.GripOf(w.GroundCollider) < 0.8f) offRoad += 0.25f;
            }
            float slide = grounded > 0 ? Mathf.Max(Mathf.InverseLerp(0.07f, 0.2f, latSlip), Mathf.InverseLerp(0.1f, 0.35f, longSlip)) : 0f;
            slide *= Mathf.InverseLerp(1f, 5f, speed) * (1f - offRoad);
            Play(_squeal, slide * slide * fx * 0.55f, 0.85f + 0.3f * slide, blend);
            Play(_rumble, offRoad * Mathf.InverseLerp(1f, 25f, speed) * fx * 0.6f, 0.7f + speed / 60f, blend);

            // ---- wind (only worth hearing for the car the camera is on)
            float windLevel = listenerDistance < 12f ? Mathf.Pow(Mathf.InverseLerp(30f, 260f, speed * 3.6f), 1.6f) : 0f;
            Play(_wind, windLevel * fx * (inside ? 0.25f : 0.45f), 0.7f + speed / 120f, 0f);

            // ---- scrapes fade out unless a contact keeps them going
            Play(_scrape, _scrapeLevel * fx * 0.6f, 0.9f + _scrapeLevel * 0.2f, blend);
            _scrapeLevel = Mathf.MoveTowards(_scrapeLevel, 0f, dt * 6f);

            _lastRpm = rpm;
            _lastSpeed = speed;
        }

        private static void Set(AudioSource s, float pitch, float volume, float blend)
        {
            s.pitch = Mathf.Clamp(pitch, 0.2f, 3f);
            s.volume = Mathf.Clamp01(volume);
            s.spatialBlend = blend;
        }

        /// <summary>Like Set, but starts and stops the loop so silent sounds don't take a voice.</summary>
        private static void Play(AudioSource s, float volume, float pitch, float blend)
        {
            if (s == null) return;
            bool want = volume > 0.004f;
            if (want && !s.isPlaying) { s.time = Random.value * s.clip.length * 0.9f; s.Play(); }
            if (!want && s.isPlaying) s.Stop();
            Set(s, pitch, volume, blend);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!_ready || Time.time - _lastImpact < 0.12f) return;
            float impulse = collision.impulse.magnitude / Mathf.Max(1f, _spec.massKg);
            if (impulse < 0.6f) return;
            _lastImpact = Time.time;
            float level = Mathf.InverseLerp(0.6f, 8f, impulse);
            _shots.pitch = Random.Range(0.85f, 1.1f) * Mathf.Lerp(1.1f, 0.85f, level);
            _shots.PlayOneShot(EngineSound.Impact(Random.Range(0, 3)), (0.3f + 0.7f * level) * GameAudio.Effects);
        }

        private void OnCollisionStay(Collision collision)
        {
            if (!_ready) return;
            Vector3 rel = collision.relativeVelocity;
            if (collision.contactCount > 0)
            {
                Vector3 n = collision.GetContact(0).normal;
                rel -= Vector3.Dot(rel, n) * n;
            }
            // Wheels touch the ground through raycasts, so any body contact is a scrape.
            float sliding = Mathf.InverseLerp(1f, 15f, rel.magnitude);
            _scrapeLevel = Mathf.Max(_scrapeLevel, sliding);
        }
    }
}
