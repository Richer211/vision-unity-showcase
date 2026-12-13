using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Showcase.Shared;
using UnityEngine;

namespace Showcase.PuzzleBot
{
    public struct PoseSample
    {
        public int Id;
        public double Stamp;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    public class PoseFileException : Exception
    {
        public PoseFileException(string message) : base(message) { }
    }

    /// <summary>
    /// Reads puzzlebot_linked_poses_v1: "id stamp tx ty tz qx qy qz qw" in camera_link, converted to Unity on load.
    /// </summary>
    public static class PoseFile
    {
        public const int MinimumCount = 70;
        public static readonly int[] RequiredIds = { 1, 21, 183, 184 };

        private const float CheckTolerance = 1e-4f;

        private struct Checkpoint
        {
            public int Id;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        private static readonly Checkpoint[] Checkpoints =
        {
            new Checkpoint { Id = 1, Position = new Vector3(0f, 0f, 0f), Rotation = new Quaternion(0f, 0f, 0f, 1f) },
            new Checkpoint { Id = 21, Position = new Vector3(0.013920f, 0.007909f, 0.039575f), Rotation = new Quaternion(-0.010124f, 0.152972f, -0.029213f, 0.987747f) },
            new Checkpoint { Id = 183, Position = new Vector3(-0.022816f, 0.030310f, 0.065983f), Rotation = new Quaternion(-0.010462f, 0.187044f, -0.067544f, 0.979971f) },
        };

        public static List<PoseSample> Load(string path)
        {
            if (!File.Exists(path))
                throw new PoseFileException("Pose file not found: " + path);

            string[] lines;
            try
            {
                lines = File.ReadAllLines(path);
            }
            catch (Exception e)
            {
                throw new PoseFileException("Cannot read pose file: " + e.Message);
            }

            var samples = new List<PoseSample>();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#"))
                    continue;

                int lineNumber = i + 1;
                string[] cols = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (cols.Length != 9)
                    throw new PoseFileException($"Line {lineNumber}: expected 9 columns, got {cols.Length}");

                if (!int.TryParse(cols[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
                    throw new PoseFileException($"Line {lineNumber}: bad id '{cols[0]}'");

                var v = new double[8];
                for (int c = 0; c < 8; c++)
                {
                    if (!double.TryParse(cols[c + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out v[c]))
                        throw new PoseFileException($"Line {lineNumber}: bad number '{cols[c + 1]}'");
                }

                if (samples.Count > 0 && v[0] <= samples[samples.Count - 1].Stamp)
                    throw new PoseFileException($"Line {lineNumber}: stamp {v[0]} is not after the previous stamp");

                samples.Add(new PoseSample
                {
                    Id = id,
                    Stamp = v[0],
                    Position = CameraFrame.ToUnity((float)v[1], (float)v[2], (float)v[3]),
                    Rotation = CameraFrame.ToUnity((float)v[4], (float)v[5], (float)v[6], (float)v[7]),
                });
            }

            if (samples.Count < MinimumCount)
                throw new PoseFileException($"Expected at least {MinimumCount} poses, got {samples.Count}");

            foreach (int required in RequiredIds)
            {
                if (IndexOf(samples, required) < 0)
                    throw new PoseFileException($"Missing node {required}");
            }

            return samples;
        }

        public static int IndexOf(List<PoseSample> samples, int id)
        {
            for (int i = 0; i < samples.Count; i++)
            {
                if (samples[i].Id == id)
                    return i;
            }
            return -1;
        }

        /// <summary>Returns an empty list when nodes 1, 21 and 183 match the spec after conversion.</summary>
        public static List<string> SelfCheck(List<PoseSample> samples)
        {
            var failures = new List<string>();
            foreach (var check in Checkpoints)
            {
                var s = samples[IndexOf(samples, check.Id)];
                if (!CameraFrame.Near(s.Position, check.Position, CheckTolerance))
                    failures.Add($"node {check.Id} position {Format(s.Position)} != {Format(check.Position)}");
                if (!CameraFrame.Near(s.Rotation, check.Rotation, CheckTolerance))
                    failures.Add($"node {check.Id} rotation {Format(s.Rotation)} != {Format(check.Rotation)}");
            }
            return failures;
        }

        public static float PathLength(List<PoseSample> samples)
        {
            float length = 0f;
            for (int i = 1; i < samples.Count; i++)
                length += Vector3.Distance(samples[i - 1].Position, samples[i].Position);
            return length;
        }

        public static string Format(Vector3 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:F6}, {1:F6}, {2:F6})", v.x, v.y, v.z);
        }

        public static string Format(Quaternion q)
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:F6}, {1:F6}, {2:F6}, {3:F6})", q.x, q.y, q.z, q.w);
        }
    }
}
