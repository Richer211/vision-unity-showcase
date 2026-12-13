using UnityEngine;

namespace Showcase.Shared
{
    /// <summary>
    /// Playback time on the recording clock. Runs from the first stamp to the last stamp, then stops.
    /// </summary>
    public class PlaybackClock
    {
        public float[] Speeds { get; }
        public float Speed { get; private set; }
        public bool Playing { get; private set; }
        public double StartStamp { get; private set; }
        public double EndStamp { get; private set; }

        /// <summary>Seconds since the first stamp.</summary>
        public double Elapsed { get; private set; }

        public double Stamp => StartStamp + Elapsed;
        public double Duration => EndStamp - StartStamp;
        public bool AtEnd => Elapsed >= Duration;

        public PlaybackClock(float[] speeds, float defaultSpeed)
        {
            Speeds = speeds;
            Speed = defaultSpeed;
        }

        public void SetRange(double startStamp, double endStamp)
        {
            StartStamp = startStamp;
            EndStamp = endStamp;
            Elapsed = 0;
        }

        public void Play()
        {
            if (AtEnd)
                return;
            Playing = true;
        }

        public void Pause()
        {
            Playing = false;
        }

        public void TogglePlay()
        {
            if (Playing)
                Pause();
            else
                Play();
        }

        public void Restart()
        {
            Elapsed = 0;
            Playing = false;
        }

        public void SetSpeed(float speed)
        {
            Speed = speed;
        }

        public void Tick(float deltaTime)
        {
            if (!Playing)
                return;
            Elapsed += deltaTime * Speed;
            if (Elapsed >= Duration)
            {
                Elapsed = Duration;
                Playing = false;
            }
        }

        public static string SpeedLabel(float speed)
        {
            return speed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x";
        }
    }
}
