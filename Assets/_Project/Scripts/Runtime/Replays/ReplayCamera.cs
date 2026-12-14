using System.Collections.Generic;
using GTR.Cameras;
using GTR.Race;
using GTR.Tracks;
using UnityEngine;

namespace GTR.Replays
{
    /// <summary>
    /// The cameras of a replay. TV: trackside cameras worked out from the track's centreline,
    /// each picking the car up as it approaches and zooming to follow it past; when a camera
    /// can't see the car (a tunnel wall, a hill) the next one along takes over, or an aerial view
    /// if none can. Plus a chase view, the bumper and hood views, the driver's view from inside the
    /// car (<see cref="CockpitView"/>), a camera on the car's flank and an aerial view.
    /// </summary>
    public sealed class ReplayCamera
    {
        public enum Mode { TV, Chase, Bumper, Hood, Cockpit, Side, Aerial }

        public static readonly string[] ModeNames = { "TV", "CHASE", "BUMPER", "HOOD", "IN CAR", "SIDE", "AERIAL" };

        /// <summary>A trackside camera: where it stands and where along the lap it looks.</summary>
        public struct Spot
        {
            public Vector3 Position;
            /// <summary>Distance from the start line it's level with, metres.</summary>
            public float Along;
            /// <summary>Inside a tunnel or under a roof.</summary>
            public bool Covered;
        }

        private const float Spacing = 115f;
        private const float FrameSize = 7.5f;      // metres the TV zoom keeps in shot
        private const float MinFov = 7f, MaxFov = 55f;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        private readonly Camera _camera;
        private readonly TrackInfo _track;
        private readonly List<Spot> _spots;
        private readonly float _baseFov, _baseNear;
        private readonly Vector3 _bumper, _hood;
        private readonly CockpitView _cockpit;

        private int _spot = -1;
        private int _hint = -1;
        private float _occluded;
        private bool _fallback;
        private float _yaw;
        private Vector3 _velocity;

        public Mode CurrentMode { get; set; } = Mode.TV;
        /// <summary>The in-car camera's state (while <see cref="Mode.Cockpit"/> shows a car with a cockpit).</summary>
        public CockpitView Cockpit => _cockpit;
        public IReadOnlyList<Spot> Spots => _spots;
        /// <summary>Which trackside camera is live (-1 when the aerial view stands in).</summary>
        public int ActiveSpot => _fallback ? -1 : _spot;
        public string Name => ModeNames[(int)CurrentMode];

        public ReplayCamera(Camera camera, TrackInfo track, Vector3 bumperOffset, Vector3 hoodOffset)
        {
            _camera = camera;
            _track = track;
            _baseFov = camera != null ? camera.fieldOfView : 60f;
            _baseNear = camera != null ? camera.nearClipPlane : 0.3f;
            _cockpit = new CockpitView(this);
            _bumper = bumperOffset;
            _hood = hoodOffset;
            _spots = track != null && track.Centreline != null && track.Centreline.Length >= 8 ? BuildSpots(track) : new List<Spot>();
            if (_spots.Count == 0 && CurrentMode == Mode.TV) CurrentMode = Mode.Chase;
        }

        public void Next(int step)
        {
            int count = ModeNames.Length;
            int mode = ((int)CurrentMode + step + count * 4) % count;
            if (mode == (int)Mode.TV && _spots.Count == 0) mode = (mode + (step >= 0 ? 1 : count - 1)) % count;
            CurrentMode = (Mode)mode;
        }

        /// <summary>
        /// Moves the camera to show a car. <paramref name="cut"/> snaps instead of easing (new car,
        /// new camera, a jump in time). <paramref name="dt"/> is how much replay time passed, unsigned.
        /// </summary>
        public void Follow(Transform car, Vector3 velocity, float dt, bool cut)
        {
            if (_camera == null || car == null) return;
            _velocity = velocity;
            Transform cam = _camera.transform;
            float blend = cut ? 1f : 1f - Mathf.Exp(-10f * dt);

            if (CurrentMode == Mode.Cockpit)
            {
                if (_cockpit.Car != car && !_cockpit.Enter(car))
                {
                    // No cockpit: the hood view stands in.
                    LeaveCar();
                    cam.SetPositionAndRotation(car.TransformPoint(_hood), car.rotation);
                    _camera.fieldOfView = _baseFov;
                    return;
                }
                if (cut) _cockpit.Reset();
                _cockpit.Apply(_camera, cut ? 0f : dt);
                return;
            }
            LeaveCar();

            switch (CurrentMode)
            {
                case Mode.TV:
                    TV(car, dt, cut);
                    return;
                case Mode.Chase:
                    Chase(car, dt, cut);
                    break;
                case Mode.Bumper:
                    cam.SetPositionAndRotation(car.TransformPoint(_bumper), car.rotation);
                    break;
                case Mode.Hood:
                    cam.SetPositionAndRotation(car.TransformPoint(_hood), car.rotation);
                    break;
                case Mode.Side:
                {
                    // Out from the flank (clear of the mirrors), low, by the rear wheel, looking along the car and slightly in.
                    Bounds body = BodyBounds(car);
                    Vector3 at = new Vector3(body.max.x + 0.55f, Mathf.Max(0.45f, body.min.y + 0.5f), Mathf.Lerp(body.min.z, body.max.z, 0.2f));
                    cam.SetPositionAndRotation(car.TransformPoint(at), car.rotation * Quaternion.Euler(3f, -5f, 0f));
                    break;
                }
                case Mode.Aerial:
                    Aerial(car, blend);
                    return;
            }
            _camera.fieldOfView = _baseFov;
        }

        private readonly Dictionary<Transform, Bounds> _bodies = new Dictionary<Transform, Bounds>();

        /// <summary>The car's bodywork in car space (from its model, not the blob shadow).</summary>
        private Bounds BodyBounds(Transform car)
        {
            if (_bodies.TryGetValue(car, out Bounds cached)) return cached;
            bool any = false;
            Bounds bounds = new Bounds(new Vector3(0f, 0.7f, 0f), new Vector3(1.8f, 1.3f, 4.3f));
            foreach (MeshFilter mesh in car.GetComponentsInChildren<MeshFilter>())
            {
                if (mesh.sharedMesh == null || mesh.name == "Shadow") continue;
                Bounds local = mesh.sharedMesh.bounds;
                Vector3 c = local.center, e = local.extents;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = c + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    Vector3 p = car.InverseTransformPoint(mesh.transform.TransformPoint(corner));
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                    else bounds.Encapsulate(p);
                }
            }
            _bodies[car] = bounds;
            return bounds;
        }

        /// <summary>Puts the camera's lens back (and gets out of the car, for the in-car camera).</summary>
        public void ResetFov()
        {
            LeaveCar();
            if (_camera != null) _camera.fieldOfView = _baseFov;
        }

        private void LeaveCar()
        {
            if (!_cockpit.Active) return;
            _cockpit.Leave();
            if (_camera != null) _camera.nearClipPlane = _baseNear;
        }

        // ------------------------------------------------------------ views

        private void Chase(Transform car, float dt, bool cut)
        {
            Transform cam = _camera.transform;
            float carYaw = car.eulerAngles.y;
            _yaw = cut ? carYaw : Mathf.LerpAngle(_yaw, carYaw, 1f - Mathf.Exp(-4f * dt));
            Vector3 desired = car.position + Quaternion.Euler(0f, _yaw, 0f) * new Vector3(0f, 1.9f, -6.2f);
            Vector3 position = cut ? desired : Vector3.Lerp(cam.position, desired, 1f - Mathf.Exp(-8f * dt));
            Vector3 lag = position - desired;
            if (lag.sqrMagnitude > 9f) position = desired + lag.normalized * 3f;
            cam.position = position;
            cam.LookAt(car.position + Vector3.up * 0.9f);
        }

        private void Aerial(Transform car, float blend)
        {
            Transform cam = _camera.transform;
            Vector3 forward = Flat(_velocity.sqrMagnitude > 4f ? _velocity : car.forward);
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            Vector3 desired = car.position - forward * 26f + right * 12f + Vector3.up * 22f;
            cam.position = Vector3.Lerp(cam.position, desired, blend);
            Quaternion look = Quaternion.LookRotation(car.position + forward * 4f - cam.position);
            cam.rotation = Quaternion.Slerp(cam.rotation, look, blend);
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, 42f, blend);
        }

        private void TV(Transform car, float dt, bool cut)
        {
            Transform cam = _camera.transform;
            if (cut) _hint = -1; // a jump in time: look for the car round the whole lap
            int wanted = SpotFor(car.position);
            if (wanted != _spot)
            {
                _spot = wanted;
                _occluded = 0f;
                _fallback = false;
                cut = true;
            }

            Vector3 target = car.position + Vector3.up * 0.6f;
            if (!_fallback && !Sees(_spots[_spot].Position, target))
            {
                _occluded += dt;
                if (_occluded > 0.2f || cut)
                {
                    // The next camera along, or the one before, if either can see the car; else the aerial view.
                    int n = _spots.Count;
                    int next = (_spot + 1) % n, previous = (_spot - 1 + n) % n;
                    if (Sees(_spots[next].Position, target)) _spot = next;
                    else if (Sees(_spots[previous].Position, target)) _spot = previous;
                    else _fallback = true;
                    _occluded = 0f;
                    cut = true;
                }
            }
            else _occluded = 0f;

            if (_fallback)
            {
                Aerial(car, cut ? 1f : 1f - Mathf.Exp(-6f * dt));
                return;
            }

            Vector3 position = _spots[_spot].Position;
            float distance = Vector3.Distance(position, target);
            float fov = Mathf.Clamp(2f * Mathf.Atan(FrameSize * 0.5f / Mathf.Max(distance, 1f)) * Mathf.Rad2Deg, MinFov, MaxFov);
            // Lead the car a little, like a camera operator.
            Vector3 aim = target + _velocity * 0.12f;
            Quaternion look = Quaternion.LookRotation(aim - position);
            cam.position = position;
            if (cut)
            {
                cam.rotation = look;
                _camera.fieldOfView = fov;
            }
            else
            {
                cam.rotation = Quaternion.Slerp(cam.rotation, look, 1f - Mathf.Exp(-14f * dt));
                _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, fov, 1f - Mathf.Exp(-5f * dt));
            }
        }

        /// <summary>The trackside camera covering a point: from a little before each camera to a little after it.</summary>
        private int SpotFor(Vector3 position)
        {
            _hint = _track.Project(position, _hint, 40, out float along, out _);
            return SpotAt(_spots, along, _track.LoopLength);
        }

        /// <summary>Which spot covers a distance along the lap: its camera is up to 60% of a gap ahead, or 40% behind.</summary>
        public static int SpotAt(IReadOnlyList<Spot> spots, float along, float loop)
        {
            int best = 0;
            float bestScore = float.MaxValue;
            for (int i = 0; i < spots.Count; i++)
            {
                // Signed distance of the point past the camera, -loop/2..loop/2.
                float past = Mathf.Repeat(along - spots[i].Along + loop * 0.5f, loop) - loop * 0.5f;
                float gap = loop / spots.Count;
                // Covered from 0.6 gap before to 0.4 gap after; outside that, the nearest edge wins.
                float score = past < -0.6f * gap ? -0.6f * gap - past : past >= 0.4f * gap ? past - 0.4f * gap : -1f;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------ trackside spots

        /// <summary>
        /// Trackside cameras about every <see cref="Spacing"/> metres: on the outside of the bend
        /// ahead, back from the edge and up on the ground there, choosing among a few positions
        /// the one that sees most of its stretch of road. Under a roof the camera goes on the wall.
        /// </summary>
        public static List<Spot> BuildSpots(TrackInfo track)
        {
            var spots = new List<Spot>();
            float loop = track.LoopLength;
            int count = Mathf.Max(6, Mathf.RoundToInt(loop / Spacing));
            float gap = loop / count;
            float half = Mathf.Max(3f, track.RoadHalfWidth);

            for (int k = 0; k < count; k++)
            {
                // Just past the start line first, so the grid is in view of camera 0's stretch.
                float along = Mathf.Repeat(k * gap + gap * 0.25f, loop);
                RaceDirector.PointAtDistance(track, along, out Vector3 point, out Vector3 forward, out Vector3 right);
                RaceDirector.PointAtDistance(track, along + 45f, out _, out Vector3 ahead, out _);
                float turn = Vector3.SignedAngle(forward, ahead, Vector3.up); // positive = bends right
                float side = Mathf.Abs(turn) > 6f ? (turn > 0f ? -1f : 1f) : (k % 2 == 0 ? 1f : -1f);
                Vector3 road = point + Vector3.up * 1f;

                bool covered = Roofed(point);
                Spot spot = new Spot { Along = along, Covered = covered };
                if (covered)
                {
                    spot.Position = point + right * (side * half * 0.85f) + Vector3.up * 2.6f;
                    spots.Add(spot);
                    continue;
                }

                // Candidates: back from the edge and up, best view of the stretch first.
                float bestScore = -1f;
                Vector3 best = point + right * (side * (half + 6f)) + Vector3.up * 4f;
                float[] offsets = { half + 7f, half + 13f, half + 4f, half + 20f };
                float[] heights = { 3.5f, 7f, 12f };
                foreach (float sideSign in new[] { side, -side })
                {
                    foreach (float offset in offsets)
                    {
                        foreach (float height in heights)
                        {
                            Vector3 foot = point + right * (sideSign * offset);
                            float ground = GroundHeight(foot, point.y) ?? point.y;
                            Vector3 candidate = new Vector3(foot.x, Mathf.Max(ground, point.y - 2f) + height, foot.z);
                            float score = 0f;
                            for (float d = -0.6f; d <= 0.41f; d += 0.2f)
                            {
                                RaceDirector.PointAtDistance(track, along + d * gap, out Vector3 p, out _, out _);
                                if (Sees(candidate, p + Vector3.up * 0.8f)) score += 1f;
                            }
                            if (!Sees(candidate, road)) score *= 0.5f;
                            // Prefer the outside of the bend and lower cameras, all else equal.
                            score += (sideSign == side ? 0.3f : 0f) - height * 0.01f;
                            if (score > bestScore) { bestScore = score; best = candidate; }
                        }
                    }
                    if (bestScore >= 6f) break; // sees all of it from the outside
                }
                spot.Position = best;
                spots.Add(spot);
            }
            return spots;
        }

        /// <summary>Something overhead (a tunnel, a bridge) above a point of the road.</summary>
        private static bool Roofed(Vector3 point)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * 1.5f, Vector3.up, Hits, 25f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Hits[i].rigidbody == null) return true;
            return false;
        }

        /// <summary>Height of the ground (not cars) below a point, looking down from well above the road.</summary>
        public static float? GroundHeight(Vector3 at, float roadHeight)
        {
            Vector3 from = new Vector3(at.x, roadHeight + 40f, at.z);
            int count = Physics.RaycastNonAlloc(from, Vector3.down, Hits, 120f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            float? height = null;
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].rigidbody != null) continue;
                if (Hits[i].distance < best) { best = Hits[i].distance; height = Hits[i].point.y; }
            }
            return height;
        }

        /// <summary>A clear line from a camera to a point; cars don't block it.</summary>
        public static bool Sees(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float length = d.magnitude;
            if (length < 0.01f) return true;
            int count = Physics.RaycastNonAlloc(from, d / length, Hits, length - 0.3f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Hits[i].rigidbody == null) return false;
            return true;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward;
        }
    }
}
