using System;
using System.Collections.Generic;
using GTR.Race;
using GTR.Vehicles;
using GTR.Weather;
using UnityEngine;

namespace GTR.Replays
{
    /// <summary>
    /// Records every car on track for a replay, <see cref="ReplayData.SampleRate"/> times a second
    /// of game time, along with the race clock, time of day and weather. Placed by the race session
    /// for every drive; keeps the last <see cref="MaxMinutes"/> minutes.
    /// </summary>
    public class ReplayRecorder : MonoBehaviour
    {
        public const float MaxMinutes = 45f;

        /// <summary>A car to record and where to read its race position and laps.</summary>
        public sealed class Entry
        {
            public string Name;
            public VehicleController Car;
            public bool IsPlayer;
            public Func<int> Place;
            public Func<int> Laps;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<VehicleController> _cars = new List<VehicleController>();
        private ReplayData _data;
        private WeatherSystem _weather;
        private Func<float> _clock;
        private float _next;

        public ReplayData Data => _data;
        /// <summary>The recorded cars, in the replay's order.</summary>
        public IReadOnlyList<VehicleController> Cars => _cars;
        /// <summary>Long enough to be worth watching.</summary>
        public bool HasReplay => _data != null && _data.Duration >= 2f;

        /// <param name="data">The replay's header (track, title, laps, clock); the cars are added from <paramref name="entries"/>.</param>
        /// <param name="clock">The race clock for the overlay; null for none.</param>
        public void Begin(ReplayData data, IEnumerable<Entry> entries, WeatherSystem weather, Func<float> clock)
        {
            _data = data;
            _weather = weather;
            _clock = clock;
            _entries.Clear();
            _cars.Clear();
            foreach (Entry e in entries)
            {
                if (e?.Car == null) continue;
                _entries.Add(e);
                _cars.Add(e.Car);
                _data.AddCar(e.Name, e.Car.Spec != null ? e.Car.Spec.id : null, e.IsPlayer);
            }
            _next = GameClock.Now;
            Sample(GameClock.Now);
        }

        private void FixedUpdate()
        {
            if (_data == null) return;
            float now = GameClock.Now;
            if (now + 1e-4f < _next) return;
            Sample(now);
            float interval = 1f / ReplayData.SampleRate;
            _next += interval;
            if (_next <= now) _next = now + interval;
        }

        /// <summary>Takes one sample of every car now (tests call it directly).</summary>
        public void Sample(float now)
        {
            if (_data == null) return;
            // Two samples at the same time (stepping straight after Begin) would make a zero-length span.
            if (_data.Count > 0 && now <= _data.EndTime) return;

            _data.World.Add(new WorldFrame
            {
                Time = now,
                Clock = _clock != null ? _clock() : 0f,
                Hour = _weather != null ? _weather.Hour : 12f,
                Cloud = _weather != null ? _weather.CloudCover : 0f,
                Rain = _weather != null ? _weather.RainAmount : 0f,
                Wetness = TrackConditions.Wetness,
            });
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                List<CarFrame> frames = _data.Cars[i].Frames;
                if (e.Car == null && frames.Count > 0) frames.Add(frames[frames.Count - 1]);
                else frames.Add(Capture(e.Car, e.Place != null ? e.Place() : 0, e.Laps != null ? e.Laps() : 0));
            }
            if (_data.Duration > MaxMinutes * 60f + 30f) _data.TrimTo(MaxMinutes * 60f);
        }

        /// <summary>A car as it is now (a destroyed car keeps its last frame).</summary>
        public static CarFrame Capture(VehicleController car, int place, int laps)
        {
            if (car == null || car.Body == null || car.Wheels == null || car.Wheels[0] == null)
                return new CarFrame { Rotation = Quaternion.identity };
            VehicleController.Wheel[] w = car.Wheels;
            return new CarFrame
            {
                Position = car.Body.position,
                Rotation = car.Body.rotation,
                Velocity = car.Velocity,
                SteerLeft = w[0].SteerAngle,
                SteerRight = w[1].SteerAngle,
                Drop = new Vector4(car.WheelDrop(0), car.WheelDrop(1), car.WheelDrop(2), car.WheelDrop(3)),
                OmegaFront = 0.5f * (w[0].Omega + w[1].Omega),
                OmegaRear = 0.5f * (w[2].Omega + w[3].Omega),
                Rpm = car.EngineRpm,
                Gear = (sbyte)Mathf.Clamp(car.Gear, -1, 12),
                Brake = (byte)Mathf.RoundToInt(Mathf.Clamp01(car.BrakeInput) * 255f),
                Place = (byte)Mathf.Clamp(place, 0, 255),
                Lap = (byte)Mathf.Clamp(laps, 0, 255),
            };
        }
    }
}
