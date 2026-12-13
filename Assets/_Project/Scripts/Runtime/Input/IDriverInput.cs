namespace GTR.Input
{
    /// <summary>
    /// Everything a car needs from whoever is driving it. Player input, AI drivers and
    /// (later) the steering wheel all implement this, so vehicles never care where
    /// the commands come from.
    /// </summary>
    public interface IDriverInput
    {
        /// <summary>-1 = full left, +1 = full right.</summary>
        float Steer { get; }

        /// <summary>0..1</summary>
        float Throttle { get; }

        /// <summary>0..1</summary>
        float Brake { get; }

        bool Handbrake { get; }

        /// <summary>True only on the frame the button went down.</summary>
        bool ShiftUpPressed { get; }

        /// <summary>True only on the frame the button went down.</summary>
        bool ShiftDownPressed { get; }
    }
}
