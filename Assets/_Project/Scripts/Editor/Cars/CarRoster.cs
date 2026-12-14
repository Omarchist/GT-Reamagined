using GTR.Vehicles;

namespace GTR.EditorTools.Cars
{
    /// <summary>
    /// Driving data for the roster cars (see docs/CARS.md for the models). All makes and
    /// figures are fictional, pitched at what a car of that class and era would do.
    /// Final drive and drag are derived from the top speed by CarSpec.ApplyDerivedValues.
    /// Edit here, then run GTR > Cars > Build Car Catalog.
    /// </summary>
    internal static class CarRoster
    {
        internal class Entry
        {
            public string Id, Manufacturer, Model, Class, Description;
            public int Year;
            public DriveLayout Layout;
            public float Mass, FrontWeight, ComHeight = 0.46f;
            public float PowerPS, PowerRpm, TorqueRpm, TorqueRise = 1.15f, Idle = 850f, Redline, EngineInertia = 0.12f;
            public float[] Gears;
            public float Reverse = 3.3f, ShiftTime = 0.22f;
            public float AwdFront = 0.4f, Lsd = 0.3f;
            public float TopSpeed;
            public float Downforce, AeroFront = 0.45f;
            public float Grip, BrakeG = 1.25f, BrakeBias = 0.66f;
            public float SpringHz = 1.7f, Damping = 0.4f, ArbFront = 0.6f, ArbRear = 0.4f;
            public float Steer = 34f, SteerHalf = 110f;
            public int Cylinders = 4;
            public EngineLayout Engine = EngineLayout.Inline;
            public bool Turbo;
        }

        /// <summary>Showroom order.</summary>
        internal static readonly Entry[] Cars =
        {
            new Entry
            {
                Id = "hoshiro_raiden_rs", Manufacturer = "Hoshiro", Model = "Raiden RS", Year = 1996,
                Cylinders = 4, Engine = EngineLayout.Flat, Turbo = true,
                Class = "Sports sedan", Layout = DriveLayout.AWD,
                Description = "Rally-bred turbo sedan. Four-wheel drive puts all of it down, wet or dry.",
                Mass = 1260f, FrontWeight = 0.59f, ComHeight = 0.48f,
                PowerPS = 330f, PowerRpm = 6500f, TorqueRpm = 4000f, TorqueRise = 1.35f, Redline = 7600f,
                Gears = new[] { 3.17f, 1.94f, 1.40f, 1.06f, 0.83f, 0.70f },
                AwdFront = 0.42f, Lsd = 0.45f, TopSpeed = 250f, Grip = 1.08f, BrakeG = 1.35f,
                SpringHz = 1.9f, Damping = 0.42f,
            },
            new Entry
            {
                Id = "tetsuda_kaze_gtt", Manufacturer = "Tetsuda", Model = "Kaze GT Twin Turbo", Year = 1994,
                Cylinders = 6, Engine = EngineLayout.Inline, Turbo = true,
                Class = "Sports coupe", Layout = DriveLayout.FR,
                Description = "Long-legged twin-turbo GT. Brutal in a straight line, needs respect on the throttle.",
                Mass = 1480f, FrontWeight = 0.53f, ComHeight = 0.47f,
                PowerPS = 330f, PowerRpm = 5800f, TorqueRpm = 3600f, TorqueRise = 1.35f, Redline = 6800f,
                Gears = new[] { 3.83f, 2.36f, 1.69f, 1.31f, 1.00f, 0.79f },
                Lsd = 0.4f, TopSpeed = 270f, Grip = 1.06f, BrakeG = 1.3f, SpringHz = 1.75f,
            },
            new Entry
            {
                Id = "tetsuda_kaze_rc", Manufacturer = "Tetsuda", Model = "Kaze RC", Year = 1994,
                Cylinders = 6, Engine = EngineLayout.Inline, Turbo = true,
                Class = "GT race car", Layout = DriveLayout.FR,
                Description = "Stripped, winged and on slicks. The fastest thing in the paddock through a corner.",
                Mass = 1150f, FrontWeight = 0.52f, ComHeight = 0.40f,
                PowerPS = 500f, PowerRpm = 7200f, TorqueRpm = 5200f, TorqueRise = 1.2f, Idle = 1200f, Redline = 8200f, EngineInertia = 0.08f,
                Gears = new[] { 2.80f, 2.05f, 1.62f, 1.33f, 1.12f, 0.96f }, ShiftTime = 0.12f,
                Lsd = 0.6f, TopSpeed = 290f, Downforce = 1.4f, AeroFront = 0.42f,
                Grip = 1.38f, BrakeG = 1.8f, BrakeBias = 0.62f,
                SpringHz = 2.8f, Damping = 0.5f, ArbFront = 0.9f, ArbRear = 0.6f, Steer = 28f, SteerHalf = 140f,
            },
            new Entry
            {
                Id = "peyrac_vif_19", Manufacturer = "Peyrac", Model = "Vif 1.9", Year = 1989,
                Cylinders = 4, Engine = EngineLayout.Inline,
                Class = "Hot hatch", Layout = DriveLayout.FF,
                Description = "Light, eager and happy to lift a rear wheel. Momentum is everything.",
                Mass = 920f, FrontWeight = 0.62f, ComHeight = 0.48f,
                PowerPS = 130f, PowerRpm = 6000f, TorqueRpm = 4750f, TorqueRise = 1.12f, Redline = 6900f,
                Gears = new[] { 3.25f, 1.85f, 1.28f, 0.97f, 0.76f },
                Lsd = 0.1f, TopSpeed = 205f, Grip = 1.0f, BrakeG = 1.2f, BrakeBias = 0.7f,
                SpringHz = 1.8f, ArbFront = 0.4f, ArbRear = 0.8f, Steer = 36f,
            },
            new Entry
            {
                Id = "ostwerk_falke_30sr", Manufacturer = "Ostwerk", Model = "Falke 3.0 SR", Year = 1992,
                Cylinders = 6, Engine = EngineLayout.Inline,
                Class = "Sports sedan", Layout = DriveLayout.FR,
                Description = "A straight-six executive express. Balanced, stable and quick everywhere.",
                Mass = 1500f, FrontWeight = 0.51f, ComHeight = 0.48f,
                PowerPS = 286f, PowerRpm = 7000f, TorqueRpm = 3900f, TorqueRise = 1.12f, Redline = 7300f,
                Gears = new[] { 4.20f, 2.49f, 1.66f, 1.24f, 1.00f, 0.83f },
                Lsd = 0.25f, TopSpeed = 250f, Grip = 1.04f, BrakeG = 1.3f, SpringHz = 1.65f,
            },
            new Entry
            {
                Id = "granville_rampart_v8", Manufacturer = "Granville", Model = "Rampart V8", Year = 1993,
                Cylinders = 8, Engine = EngineLayout.V,
                Class = "Muscle coupe", Layout = DriveLayout.FR,
                Description = "Big V8, big torque, big slides. Brakes and corners are an afterthought.",
                Mass = 1590f, FrontWeight = 0.56f, ComHeight = 0.50f,
                PowerPS = 305f, PowerRpm = 5000f, TorqueRpm = 3200f, TorqueRise = 1.35f, Idle = 700f, Redline = 5800f,
                Gears = new[] { 2.95f, 1.94f, 1.34f, 1.00f, 0.73f },
                Lsd = 0.35f, TopSpeed = 245f, Grip = 0.98f, BrakeG = 1.1f,
                SpringHz = 1.45f, Damping = 0.35f, ArbFront = 0.7f, ArbRear = 0.3f, Steer = 32f,
            },
            new Entry
            {
                Id = "velloro_aurea_v12", Manufacturer = "Velloro", Model = "Aurea V12", Year = 1995,
                Cylinders = 12, Engine = EngineLayout.V,
                Class = "Supercar", Layout = DriveLayout.MR,
                Description = "Mid-engined V12 wedge. Enormous pace, and the tail will tell you about it.",
                Mass = 1460f, FrontWeight = 0.42f, ComHeight = 0.42f,
                PowerPS = 520f, PowerRpm = 7100f, TorqueRpm = 5400f, TorqueRise = 1.12f, Idle = 950f, Redline = 7800f,
                Gears = new[] { 2.94f, 2.06f, 1.52f, 1.19f, 0.97f, 0.80f },
                Lsd = 0.45f, TopSpeed = 320f, Downforce = 0.25f, AeroFront = 0.4f,
                Grip = 1.12f, BrakeG = 1.4f, BrakeBias = 0.6f,
                SpringHz = 2.0f, Damping = 0.45f, ArbFront = 0.7f, ArbRear = 0.5f, Steer = 32f, SteerHalf = 125f,
            },
            new Entry
            {
                Id = "ashcombe_kestrel", Manufacturer = "Ashcombe", Model = "Kestrel 1.8", Year = 1991,
                Cylinders = 4, Engine = EngineLayout.Inline,
                Class = "Roadster", Layout = DriveLayout.FR,
                Description = "Small, light and perfectly balanced. Slow on the straights, a joy in the bends.",
                Mass = 1000f, FrontWeight = 0.51f, ComHeight = 0.43f,
                PowerPS = 140f, PowerRpm = 6600f, TorqueRpm = 5000f, TorqueRise = 1.1f, Redline = 7200f,
                Gears = new[] { 3.14f, 1.89f, 1.33f, 1.00f, 0.81f },
                Lsd = 0.3f, TopSpeed = 200f, Grip = 1.02f, BrakeG = 1.25f, SpringHz = 1.8f, Steer = 36f,
            },
            new Entry
            {
                Id = "arklund_fjell_turbo", Manufacturer = "Arklund", Model = "Fjell Turbo", Year = 1993,
                Cylinders = 4, Engine = EngineLayout.Inline, Turbo = true,
                Class = "Estate", Layout = DriveLayout.FR,
                Description = "A turbo brick that hauls the family and embarrasses sports cars.",
                Mass = 1520f, FrontWeight = 0.55f, ComHeight = 0.52f,
                PowerPS = 225f, PowerRpm = 5300f, TorqueRpm = 2800f, TorqueRise = 1.3f, Redline = 6300f,
                Gears = new[] { 3.54f, 2.05f, 1.38f, 1.00f, 0.81f },
                Lsd = 0.2f, TopSpeed = 235f, Grip = 0.98f, BrakeG = 1.15f,
                SpringHz = 1.5f, Damping = 0.38f, Steer = 34f,
            },
            new Entry
            {
                Id = "hoshiro_pico_13", Manufacturer = "Hoshiro", Model = "Pico 1.3", Year = 1990,
                Cylinders = 4, Engine = EngineLayout.Inline,
                Class = "City car", Layout = DriveLayout.FF,
                Description = "Tiny, frugal and fearless. Keep it flat out and never lift.",
                Mass = 790f, FrontWeight = 0.63f, ComHeight = 0.50f,
                PowerPS = 75f, PowerRpm = 6000f, TorqueRpm = 4000f, TorqueRise = 1.1f, Redline = 6800f,
                Gears = new[] { 3.42f, 1.84f, 1.21f, 0.94f, 0.76f },
                Lsd = 0f, TopSpeed = 168f, Grip = 0.93f, BrakeG = 1.1f, BrakeBias = 0.7f,
                SpringHz = 1.6f, Damping = 0.4f, ArbFront = 0.45f, ArbRear = 0.4f, Steer = 38f,
            },
            new Entry
            {
                Id = "moriya_tsubame_mrt", Manufacturer = "Moriya", Model = "Tsubame MR-T", Year = 1991,
                Cylinders = 4, Engine = EngineLayout.Inline, Turbo = true,
                Class = "Sports coupe", Layout = DriveLayout.MR,
                Description = "Small mid-engined turbo coupe. Turns in like a go-kart and snaps if you lift mid-corner.",
                Mass = 1180f, FrontWeight = 0.43f, ComHeight = 0.43f,
                PowerPS = 225f, PowerRpm = 6000f, TorqueRpm = 3600f, TorqueRise = 1.3f, Redline = 7200f,
                Gears = new[] { 3.23f, 1.90f, 1.31f, 1.03f, 0.82f },
                Lsd = 0.3f, TopSpeed = 245f, Grip = 1.05f, BrakeG = 1.3f, BrakeBias = 0.6f,
                SpringHz = 1.9f, Damping = 0.42f, ArbFront = 0.6f, ArbRear = 0.5f, Steer = 34f, SteerHalf = 115f,
            },
            new Entry
            {
                Id = "calvesi_fulmine_evo", Manufacturer = "Calvesi", Model = "Fulmine 16V Evo", Year = 1992,
                Cylinders = 4, Engine = EngineLayout.Inline, Turbo = true,
                Class = "Rally hatch", Layout = DriveLayout.AWD,
                Description = "A rally winner for the road. Short, wide and four-wheel drive; brilliant on wet tarmac.",
                Mass = 1300f, FrontWeight = 0.60f, ComHeight = 0.49f,
                PowerPS = 215f, PowerRpm = 5750f, TorqueRpm = 3500f, TorqueRise = 1.3f, Redline = 6800f,
                Gears = new[] { 3.50f, 2.18f, 1.52f, 1.08f, 0.89f },
                AwdFront = 0.47f, Lsd = 0.5f, TopSpeed = 222f, Grip = 1.04f, BrakeG = 1.3f,
                SpringHz = 1.8f, Damping = 0.42f, ArbFront = 0.55f, ArbRear = 0.5f, Steer = 36f,
            },
            new Entry
            {
                Id = "halden_regent_v8", Manufacturer = "Halden", Model = "Regent V8", Year = 1996,
                Cylinders = 8, Engine = EngineLayout.V,
                Class = "Grand tourer", Layout = DriveLayout.FR,
                Description = "Wood, leather and a 5.3 V8. Devours motorways; feels every kilo in tight corners.",
                Mass = 1720f, FrontWeight = 0.53f, ComHeight = 0.48f,
                PowerPS = 340f, PowerRpm = 5600f, TorqueRpm = 3400f, TorqueRise = 1.3f, Idle = 700f, Redline = 6000f,
                Gears = new[] { 3.10f, 1.92f, 1.32f, 1.00f, 0.76f },
                Lsd = 0.3f, TopSpeed = 268f, Grip = 1.02f, BrakeG = 1.25f,
                SpringHz = 1.5f, Damping = 0.38f, ArbFront = 0.7f, ArbRear = 0.45f, Steer = 32f,
            },
            new Entry
            {
                Id = "velloro_aurea_gtr", Manufacturer = "Velloro", Model = "Aurea GTR", Year = 1995,
                Cylinders = 12, Engine = EngineLayout.V,
                Class = "GT race car", Layout = DriveLayout.MR,
                Description = "The Aurea built for 24-hour races. Huge wing, slicks and a V12 that never stops howling.",
                Mass = 1100f, FrontWeight = 0.41f, ComHeight = 0.38f,
                PowerPS = 620f, PowerRpm = 7600f, TorqueRpm = 5800f, TorqueRise = 1.15f, Idle = 1200f, Redline = 8400f, EngineInertia = 0.08f,
                Gears = new[] { 2.70f, 2.00f, 1.58f, 1.30f, 1.10f, 0.95f }, ShiftTime = 0.1f,
                Lsd = 0.6f, TopSpeed = 318f, Downforce = 1.6f, AeroFront = 0.40f,
                Grip = 1.40f, BrakeG = 1.85f, BrakeBias = 0.58f,
                SpringHz = 2.9f, Damping = 0.5f, ArbFront = 0.9f, ArbRear = 0.65f, Steer = 28f, SteerHalf = 140f,
            },
        };

        internal static void Apply(Entry e, CarSpec spec)
        {
            spec.id = e.Id;
            spec.manufacturer = e.Manufacturer;
            spec.modelName = e.Model;
            spec.year = e.Year;
            spec.carClass = e.Class;
            spec.layout = e.Layout;
            spec.description = e.Description;

            spec.massKg = e.Mass;
            spec.frontWeight = e.FrontWeight;
            spec.centreOfMassHeight = e.ComHeight;

            spec.peakPowerPS = e.PowerPS;
            spec.peakPowerRpm = e.PowerRpm;
            spec.peakTorqueRpm = e.TorqueRpm;
            spec.torqueRise = e.TorqueRise;
            spec.idleRpm = e.Idle;
            spec.redlineRpm = e.Redline;
            spec.engineInertia = e.EngineInertia;
            spec.cylinders = e.Cylinders;
            spec.engineLayout = e.Engine;
            spec.turbo = e.Turbo;

            spec.gearRatios = (float[])e.Gears.Clone();
            spec.reverseRatio = e.Reverse;
            spec.shiftTime = e.ShiftTime;
            spec.awdFrontSplit = e.AwdFront;
            spec.lsdLock = e.Lsd;

            spec.topSpeedKmh = e.TopSpeed;
            spec.downforceArea = e.Downforce;
            spec.aeroBalanceFront = e.AeroFront;

            spec.tyreGrip = e.Grip;
            spec.brakeStrengthG = e.BrakeG;
            spec.brakeBiasFront = e.BrakeBias;

            spec.suspensionFrequency = e.SpringHz;
            spec.dampingRatio = e.Damping;
            spec.antiRollFront = e.ArbFront;
            spec.antiRollRear = e.ArbRear;

            spec.maxSteerAngle = e.Steer;
            spec.steerHalfSpeedKmh = e.SteerHalf;
        }
    }
}
