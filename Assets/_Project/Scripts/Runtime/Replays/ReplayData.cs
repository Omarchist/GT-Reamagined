using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace GTR.Replays
{
    /// <summary>One car at one moment of a replay: where it was and what the wheels, lamps and dials showed.</summary>
    public struct CarFrame
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Velocity;
        /// <summary>Front wheels' steering angles, degrees.</summary>
        public float SteerLeft, SteerRight;
        /// <summary>How far each wheel (FL, FR, RL, RR) hung below its rest position, metres.</summary>
        public Vector4 Drop;
        /// <summary>Wheel speeds, rad/s (front and rear axle averages).</summary>
        public float OmegaFront, OmegaRear;
        public float Rpm;
        public sbyte Gear;
        /// <summary>Brake pedal, 0..255 (lights the brake lamps).</summary>
        public byte Brake;
        /// <summary>Race position (practice and qualifying: by best lap), 1 = first; 0 = none.</summary>
        public byte Place;
        /// <summary>Laps completed.</summary>
        public byte Lap;

        public static CarFrame Lerp(in CarFrame a, in CarFrame b, float t)
        {
            CarFrame near = t < 0.5f ? a : b;
            return new CarFrame
            {
                Position = Vector3.LerpUnclamped(a.Position, b.Position, t),
                Rotation = Quaternion.Slerp(a.Rotation, b.Rotation, t),
                Velocity = Vector3.LerpUnclamped(a.Velocity, b.Velocity, t),
                SteerLeft = Mathf.LerpUnclamped(a.SteerLeft, b.SteerLeft, t),
                SteerRight = Mathf.LerpUnclamped(a.SteerRight, b.SteerRight, t),
                Drop = Vector4.LerpUnclamped(a.Drop, b.Drop, t),
                OmegaFront = Mathf.LerpUnclamped(a.OmegaFront, b.OmegaFront, t),
                OmegaRear = Mathf.LerpUnclamped(a.OmegaRear, b.OmegaRear, t),
                Rpm = Mathf.LerpUnclamped(a.Rpm, b.Rpm, t),
                Gear = near.Gear,
                Brake = near.Brake,
                Place = near.Place,
                Lap = near.Lap,
            };
        }
    }

    /// <summary>The rest of a moment: when it was, the race clock, and the time of day and weather.</summary>
    public struct WorldFrame
    {
        /// <summary>Game time (see GTR.Race.GameClock), seconds.</summary>
        public float Time;
        /// <summary>The race clock the overlay shows (race time, time left in a session or the lap time).</summary>
        public float Clock;
        public float Hour, Cloud, Rain, Wetness;

        public static WorldFrame Lerp(in WorldFrame a, in WorldFrame b, float t)
        {
            // The clock can wrap past midnight between two samples.
            float hour = a.Hour + Mathf.DeltaAngle(a.Hour * 15f, b.Hour * 15f) / 15f * t;
            return new WorldFrame
            {
                Time = Mathf.LerpUnclamped(a.Time, b.Time, t),
                Clock = Mathf.LerpUnclamped(a.Clock, b.Clock, t),
                Hour = Mathf.Repeat(hour, 24f),
                Cloud = Mathf.LerpUnclamped(a.Cloud, b.Cloud, t),
                Rain = Mathf.LerpUnclamped(a.Rain, b.Rain, t),
                Wetness = Mathf.LerpUnclamped(a.Wetness, b.Wetness, t),
            };
        }
    }

    /// <summary>What the clock on the replay overlay means.</summary>
    public enum ReplayClock
    {
        /// <summary>Race time since the start.</summary>
        Race,
        /// <summary>Time left in practice or qualifying.</summary>
        TimeLeft,
        /// <summary>The player's lap time (Time Trial, Free Run).</summary>
        Lap
    }

    /// <summary>A car in a replay and its frames (one per <see cref="ReplayData.World"/> frame).</summary>
    public sealed class ReplayCar
    {
        public string Name;
        public string CarId;
        public bool IsPlayer;
        public readonly List<CarFrame> Frames = new List<CarFrame>();
    }

    /// <summary>
    /// A recorded race: every car sampled <see cref="SampleRate"/> times a second with the time of
    /// day and weather, plus what's needed to show it again (track scene, names, cars). Saved as a
    /// compressed file under persistentDataPath/Replays.
    /// </summary>
    public sealed class ReplayData
    {
        public const float SampleRate = 30f;
        public const string Extension = ".replay";
        private const int Magic = 0x52525447; // "GTRR"
        private const int FileVersion = 1;

        /// <summary>Scene to load to watch it again.</summary>
        public string TrackScene;
        /// <summary>Track and layout, e.g. "Copperleaf Hills GP".</summary>
        public string TrackName;
        /// <summary>What it was, e.g. "QUICK RACE" or "RACE WEEKEND · QUALIFYING".</summary>
        public string Title;
        public DateTime Recorded = DateTime.Now;
        public int TotalLaps;
        public ReplayClock Clock;

        public readonly List<WorldFrame> World = new List<WorldFrame>();
        public readonly List<ReplayCar> Cars = new List<ReplayCar>();

        /// <summary>Set when only the header was read (the replays list): how long it is and how many cars.</summary>
        public float HeaderDuration { get; private set; }
        public int HeaderCars { get; private set; }
        /// <summary>The file it was loaded from or saved to (null if never saved).</summary>
        public string FilePath { get; private set; }

        public int Count => World.Count;
        public float StartTime => World.Count > 0 ? World[0].Time : 0f;
        public float EndTime => World.Count > 0 ? World[World.Count - 1].Time : 0f;
        public float Duration => World.Count > 1 ? EndTime - StartTime : HeaderDuration;
        public int CarCount => Cars.Count > 0 ? Cars.Count : HeaderCars;

        public int PlayerIndex
        {
            get
            {
                for (int i = 0; i < Cars.Count; i++) if (Cars[i].IsPlayer) return i;
                return 0;
            }
        }

        public ReplayCar AddCar(string name, string carId, bool player)
        {
            var car = new ReplayCar { Name = name, CarId = carId, IsPlayer = player };
            Cars.Add(car);
            return car;
        }

        /// <summary>Drops the oldest frames so the replay is at most <paramref name="seconds"/> long.</summary>
        public void TrimTo(float seconds)
        {
            if (World.Count < 2 || Duration <= seconds) return;
            float keepFrom = EndTime - seconds;
            int drop = 0;
            while (drop < World.Count - 1 && World[drop].Time < keepFrom) drop++;
            if (drop <= 0) return;
            World.RemoveRange(0, drop);
            foreach (ReplayCar car in Cars) car.Frames.RemoveRange(0, Mathf.Min(drop, car.Frames.Count));
        }

        /// <summary>
        /// The frame at or before a time and how far it is towards the next one (0..1).
        /// <paramref name="cursor"/> is the last answer, to make the search quick while playing.
        /// </summary>
        public int Locate(float time, ref int cursor, out float t)
        {
            t = 0f;
            int n = World.Count;
            if (n == 0) return -1;
            if (n == 1 || time <= World[0].Time) { cursor = 0; return 0; }
            if (time >= World[n - 1].Time) { cursor = n - 1; return n - 1; }

            cursor = Mathf.Clamp(cursor, 0, n - 2);
            // Close by: step. A jump (seek): binary search.
            if (Mathf.Abs(World[cursor].Time - time) > 2f)
            {
                int lo = 0, hi = n - 2;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (World[mid].Time <= time) lo = mid; else hi = mid - 1;
                }
                cursor = lo;
            }
            while (cursor > 0 && World[cursor].Time > time) cursor--;
            while (cursor < n - 2 && World[cursor + 1].Time <= time) cursor++;

            float span = World[cursor + 1].Time - World[cursor].Time;
            t = span > 1e-5f ? Mathf.Clamp01((time - World[cursor].Time) / span) : 0f;
            return cursor;
        }

        public CarFrame CarAt(int car, int index, float t)
        {
            List<CarFrame> frames = Cars[car].Frames;
            if (frames.Count == 0) return new CarFrame { Rotation = Quaternion.identity };
            index = Mathf.Clamp(index, 0, frames.Count - 1);
            if (index >= frames.Count - 1 || t <= 0f) return frames[index];
            return CarFrame.Lerp(frames[index], frames[index + 1], t);
        }

        public WorldFrame WorldAt(int index, float t)
        {
            index = Mathf.Clamp(index, 0, World.Count - 1);
            if (index >= World.Count - 1 || t <= 0f) return World[index];
            return WorldFrame.Lerp(World[index], World[index + 1], t);
        }

        // ------------------------------------------------------------ files

        /// <summary>Where replays are saved; automated screenshots point it at a scratch folder.</summary>
        public static string FolderOverride { get; set; }
        public static string Folder => FolderOverride ?? Path.Combine(Application.persistentDataPath, "Replays");

        /// <summary>A new file name in the replays folder, e.g. "2026-12-14_1305_Copperleaf_Hills_GP.replay".</summary>
        public string NewPath()
        {
            string name = $"{Recorded:yyyy-MM-dd_HHmmss}_{TrackName}";
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Replace(' ', '_');
            return Path.Combine(Folder, name + Extension);
        }

        /// <summary>Writes the replay (to a new file in the replays folder when no path is given). Returns the path, or null if it failed.</summary>
        public string Save(string path = null)
        {
            path ??= FilePath ?? NewPath();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var file = File.Create(path))
                using (var zip = new GZipStream(file, System.IO.Compression.CompressionLevel.Optimal))
                using (var w = new BinaryWriter(zip))
                {
                    w.Write(Magic);
                    w.Write(FileVersion);
                    w.Write(TrackScene ?? string.Empty);
                    w.Write(TrackName ?? string.Empty);
                    w.Write(Title ?? string.Empty);
                    w.Write(Recorded.ToBinary());
                    w.Write(TotalLaps);
                    w.Write((int)Clock);
                    w.Write(Duration);
                    w.Write(Cars.Count);
                    foreach (ReplayCar car in Cars)
                    {
                        w.Write(car.Name ?? string.Empty);
                        w.Write(car.CarId ?? string.Empty);
                        w.Write(car.IsPlayer);
                    }

                    int n = World.Count;
                    foreach (ReplayCar car in Cars) n = Mathf.Min(n, car.Frames.Count);
                    w.Write(n);
                    for (int i = 0; i < n; i++)
                    {
                        WorldFrame f = World[i];
                        w.Write(f.Time); w.Write(f.Clock); w.Write(f.Hour); w.Write(f.Cloud); w.Write(f.Rain); w.Write(f.Wetness);
                    }
                    foreach (ReplayCar car in Cars)
                        for (int i = 0; i < n; i++) Write(w, car.Frames[i]);
                }
                FilePath = path;
                return path;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"GTR: couldn't save replay to {path}: {e.Message}");
                return null;
            }
        }

        /// <summary>Reads a replay file; with <paramref name="headerOnly"/>, just its name, track, date and length (for the list).</summary>
        public static ReplayData Load(string path, bool headerOnly = false)
        {
            if (!File.Exists(path)) return null;
            try
            {
                using var file = File.OpenRead(path);
                using var zip = new GZipStream(file, CompressionMode.Decompress);
                using var r = new BinaryReader(zip);
                if (r.ReadInt32() != Magic || r.ReadInt32() != FileVersion) return null;
                var data = new ReplayData
                {
                    TrackScene = r.ReadString(),
                    TrackName = r.ReadString(),
                    Title = r.ReadString(),
                    Recorded = DateTime.FromBinary(r.ReadInt64()),
                    TotalLaps = r.ReadInt32(),
                    Clock = (ReplayClock)r.ReadInt32(),
                    FilePath = path,
                };
                data.HeaderDuration = r.ReadSingle();
                int cars = r.ReadInt32();
                data.HeaderCars = cars;
                if (cars < 0 || cars > 64) return null;
                for (int c = 0; c < cars; c++) data.AddCar(r.ReadString(), r.ReadString(), r.ReadBoolean());
                if (headerOnly) return data;

                int n = r.ReadInt32();
                if (n < 0 || n > 10_000_000) return null;
                for (int i = 0; i < n; i++)
                    data.World.Add(new WorldFrame
                    {
                        Time = r.ReadSingle(), Clock = r.ReadSingle(), Hour = r.ReadSingle(),
                        Cloud = r.ReadSingle(), Rain = r.ReadSingle(), Wetness = r.ReadSingle(),
                    });
                foreach (ReplayCar car in data.Cars)
                {
                    car.Frames.Capacity = n;
                    for (int i = 0; i < n; i++) car.Frames.Add(Read(r));
                }
                return data;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"GTR: couldn't read replay {path}: {e.Message}");
                return null;
            }
        }

        /// <summary>Saved replays, newest first (headers only).</summary>
        public static List<ReplayData> List()
        {
            var list = new List<ReplayData>();
            if (!Directory.Exists(Folder)) return list;
            foreach (string file in Directory.GetFiles(Folder, "*" + Extension))
            {
                ReplayData header = Load(file, true);
                if (header != null) list.Add(header);
            }
            list.Sort((a, b) => b.Recorded.CompareTo(a.Recorded));
            return list;
        }

        public static bool Delete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"GTR: couldn't delete replay {path}: {e.Message}");
                return false;
            }
        }

        private static void Write(BinaryWriter w, in CarFrame f)
        {
            w.Write(f.Position.x); w.Write(f.Position.y); w.Write(f.Position.z);
            w.Write(f.Rotation.x); w.Write(f.Rotation.y); w.Write(f.Rotation.z); w.Write(f.Rotation.w);
            w.Write(f.Velocity.x); w.Write(f.Velocity.y); w.Write(f.Velocity.z);
            w.Write(f.SteerLeft); w.Write(f.SteerRight);
            w.Write(f.Drop.x); w.Write(f.Drop.y); w.Write(f.Drop.z); w.Write(f.Drop.w);
            w.Write(f.OmegaFront); w.Write(f.OmegaRear);
            w.Write(f.Rpm);
            w.Write(f.Gear); w.Write(f.Brake); w.Write(f.Place); w.Write(f.Lap);
        }

        private static CarFrame Read(BinaryReader r)
        {
            return new CarFrame
            {
                Position = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                Rotation = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                Velocity = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                SteerLeft = r.ReadSingle(),
                SteerRight = r.ReadSingle(),
                Drop = new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                OmegaFront = r.ReadSingle(),
                OmegaRear = r.ReadSingle(),
                Rpm = r.ReadSingle(),
                Gear = r.ReadSByte(),
                Brake = r.ReadByte(),
                Place = r.ReadByte(),
                Lap = r.ReadByte(),
            };
        }
    }
}
