using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Showcase.Shared;
using UnityEngine;

namespace Showcase.Degraf
{
    public class AlarmFrame
    {
        public int Id;
        public double Stamp;
        public int SrcFrame0;
        public int SrcFrame1;
        public string Status;
        public int BlobCount;
        public float RawPct;
        public float CleanPct;
        public int BlobX;
        public int BlobY;
        public int BlobW;
        public int BlobH;
        public int BlobArea;
        public float BlobSfMm;
        public int PointCount;
        public string Ply;

        /// <summary>Byte offset of the vertex data in the ply, found when the header is validated.</summary>
        public int BodyOffset;
    }

    /// <summary>One decoded frame in Unity coordinates. Arrays are reused across frames and may be longer than Count.</summary>
    public class CloudBuffer
    {
        public Vector3[] Points = new Vector3[0];
        public Color32[] Colors = new Color32[0];
        public Vector3[] Flow = new Vector3[0];
        public int Count;

        public void Ensure(int count)
        {
            if (Points.Length < count)
            {
                Points = new Vector3[count];
                Colors = new Color32[count];
                Flow = new Vector3[count];
            }
            Count = count;
        }
    }

    public class AlarmPackageException : Exception
    {
        public AlarmPackageException(string message) : base(message) { }
    }

    /// <summary>
    /// Reads the Degraf alarm package: frames.csv, clouds/NNNN.ply (v2: xyz + rgb + scene flow, camera frame),
    /// checkpoints.csv and the sf-check lines in meta.txt. Every ply header is validated up front;
    /// vertex data is decoded one frame at a time.
    /// </summary>
    public static class AlarmPackage
    {
        public const int ExpectedFrames = 46;

        private const string FramesHeader =
            "id,stamp,src_frame0,src_frame1,status,n_blobs,raw_pct,clean_pct,blob_x,blob_y,blob_w,blob_h,blob_area,blob_sf_mm,n_points,ply";

        private const int PlyVertexBytes = 27;
        private const int MaxHeaderBytes = 4096;
        private const float CheckTolerance = 1e-4f;
        private const float MagnitudeToleranceMm = 0.06f;

        private static readonly string[] PlyProperties =
        {
            "property float x", "property float y", "property float z",
            "property uchar red", "property uchar green", "property uchar blue",
            "property float sf_x", "property float sf_y", "property float sf_z",
        };

        public static List<AlarmFrame> Load(string packageDir)
        {
            string framesPath = Path.Combine(packageDir, "frames.csv");
            if (!File.Exists(framesPath))
                throw new AlarmPackageException("missing frames.csv (" + framesPath + ")");

            string[] lines;
            try
            {
                lines = File.ReadAllLines(framesPath);
            }
            catch (Exception e)
            {
                throw new AlarmPackageException("cannot read frames.csv: " + e.Message);
            }

            if (lines.Length == 0)
                throw new AlarmPackageException("frames.csv is empty");

            int expectedColumns = FramesHeader.Split(',').Length;
            string header = lines[0].Trim();
            int headerColumns = header.Split(',').Length;
            if (headerColumns != expectedColumns)
                throw new AlarmPackageException($"frames.csv header: expected {expectedColumns} columns, got {headerColumns}");
            if (header != FramesHeader)
                throw new AlarmPackageException("frames.csv header does not match the expected columns: " + header);

            var frames = new List<AlarmFrame>();
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                    continue;
                int lineNumber = i + 1;
                string[] c = line.Split(',');
                if (c.Length != expectedColumns)
                    throw new AlarmPackageException($"frames.csv line {lineNumber}: expected {expectedColumns} columns, got {c.Length}");

                var f = new AlarmFrame
                {
                    Id = ParseInt(c[0], "id", lineNumber),
                    Stamp = ParseDouble(c[1], "stamp", lineNumber),
                    SrcFrame0 = ParseInt(c[2], "src_frame0", lineNumber),
                    SrcFrame1 = ParseInt(c[3], "src_frame1", lineNumber),
                    Status = c[4].Trim(),
                    BlobCount = ParseInt(c[5], "n_blobs", lineNumber),
                    RawPct = (float)ParseDouble(c[6], "raw_pct", lineNumber),
                    CleanPct = (float)ParseDouble(c[7], "clean_pct", lineNumber),
                    BlobX = ParseInt(c[8], "blob_x", lineNumber),
                    BlobY = ParseInt(c[9], "blob_y", lineNumber),
                    BlobW = ParseInt(c[10], "blob_w", lineNumber),
                    BlobH = ParseInt(c[11], "blob_h", lineNumber),
                    BlobArea = ParseInt(c[12], "blob_area", lineNumber),
                    BlobSfMm = (float)ParseDouble(c[13], "blob_sf_mm", lineNumber),
                    PointCount = ParseInt(c[14], "n_points", lineNumber),
                    Ply = c[15].Trim(),
                };

                if (f.Status != "IDLE" && f.Status != "MOVING")
                    throw new AlarmPackageException($"frames.csv line {lineNumber}: status '{f.Status}' is not IDLE or MOVING");
                if (f.Id != frames.Count + 1)
                    throw new AlarmPackageException($"frames.csv line {lineNumber}: id {f.Id}, expected {frames.Count + 1}");
                if (frames.Count > 0 && f.Stamp <= frames[frames.Count - 1].Stamp)
                    throw new AlarmPackageException($"frames.csv line {lineNumber}: stamp {f.Stamp} is not after the previous stamp");

                frames.Add(f);
            }

            if (frames.Count != ExpectedFrames)
                throw new AlarmPackageException($"frames.csv has {frames.Count} rows, expected {ExpectedFrames}");

            foreach (var f in frames)
            {
                if (!File.Exists(Path.Combine(packageDir, f.Ply)))
                    throw new AlarmPackageException("missing " + f.Ply);
            }

            foreach (var f in frames)
                ValidatePly(Path.Combine(packageDir, f.Ply), f);

            return frames;
        }

        private static void ValidatePly(string path, AlarmFrame frame)
        {
            byte[] head;
            long fileLength;
            try
            {
                using (var stream = File.OpenRead(path))
                {
                    fileLength = stream.Length;
                    head = new byte[(int)Math.Min(MaxHeaderBytes, fileLength)];
                    int read = 0;
                    while (read < head.Length)
                    {
                        int n = stream.Read(head, read, head.Length - read);
                        if (n == 0)
                            break;
                        read += n;
                    }
                }
            }
            catch (Exception e)
            {
                throw new AlarmPackageException($"cannot read {frame.Ply}: {e.Message}");
            }

            int bodyStart = FindHeaderEnd(head);
            if (bodyStart < 0)
                throw new AlarmPackageException($"{frame.Ply}: no end_header line");

            int vertexCount = -1;
            var properties = new List<string>();
            bool binaryLittleEndian = false;
            foreach (string raw in Encoding.ASCII.GetString(head, 0, bodyStart).Split('\n'))
            {
                string line = raw.Trim();
                if (line == "format binary_little_endian 1.0")
                    binaryLittleEndian = true;
                else if (line.StartsWith("element vertex "))
                    int.TryParse(line.Substring("element vertex ".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out vertexCount);
                else if (line.StartsWith("property "))
                    properties.Add(line);
            }

            if (!binaryLittleEndian)
                throw new AlarmPackageException($"{frame.Ply}: format is not binary_little_endian 1.0");
            if (vertexCount < 0)
                throw new AlarmPackageException($"{frame.Ply}: no element vertex line");
            if (properties.Count != PlyProperties.Length)
                throw new AlarmPackageException($"{frame.Ply}: expected v2 properties (x y z, red green blue, sf_x sf_y sf_z), got {properties.Count} properties");
            for (int i = 0; i < PlyProperties.Length; i++)
            {
                if (properties[i] != PlyProperties[i])
                    throw new AlarmPackageException($"{frame.Ply}: property {i + 1} is '{properties[i]}', expected '{PlyProperties[i]}'");
            }
            if (vertexCount != frame.PointCount)
                throw new AlarmPackageException($"{frame.Ply}: header has {vertexCount} vertices, frames.csv n_points = {frame.PointCount}");

            long needed = (long)vertexCount * PlyVertexBytes;
            long available = fileLength - bodyStart;
            if (available < needed)
                throw new AlarmPackageException($"{frame.Ply}: expected {needed} bytes of vertex data, found {available}");

            frame.BodyOffset = bodyStart;
        }

        /// <summary>Decodes one frame's vertices into buffer, converting position and scene flow to Unity axes.</summary>
        public static void LoadCloud(string packageDir, AlarmFrame frame, CloudBuffer buffer)
        {
            byte[] data;
            try
            {
                data = File.ReadAllBytes(Path.Combine(packageDir, frame.Ply));
            }
            catch (Exception e)
            {
                throw new AlarmPackageException($"cannot read {frame.Ply}: {e.Message}");
            }

            int n = frame.PointCount;
            if (data.Length - frame.BodyOffset < (long)n * PlyVertexBytes)
                throw new AlarmPackageException($"{frame.Ply}: file changed since startup, vertex data is too short");

            buffer.Ensure(n);
            var points = buffer.Points;
            var colors = buffer.Colors;
            var flow = buffer.Flow;
            int o = frame.BodyOffset;
            for (int i = 0; i < n; i++, o += PlyVertexBytes)
            {
                points[i] = CameraFrame.ToUnity(
                    BitConverter.ToSingle(data, o),
                    BitConverter.ToSingle(data, o + 4),
                    BitConverter.ToSingle(data, o + 8));
                colors[i] = new Color32(data[o + 12], data[o + 13], data[o + 14], 255);
                flow[i] = CameraFrame.ToUnity(
                    BitConverter.ToSingle(data, o + 15),
                    BitConverter.ToSingle(data, o + 19),
                    BitConverter.ToSingle(data, o + 23));
            }
        }

        private static int FindHeaderEnd(byte[] data)
        {
            byte[] marker = Encoding.ASCII.GetBytes("end_header\n");
            int limit = data.Length - marker.Length;
            for (int i = 0; i <= limit; i++)
            {
                int k = 0;
                while (k < marker.Length && data[i + k] == marker[k])
                    k++;
                if (k == marker.Length)
                    return i + marker.Length;
            }
            return -1;
        }

        private struct Checkpoint
        {
            public string Tag;
            public Vector3 Camera;
            public Vector3 Unity;
            public float MagnitudeMm;
        }

        private static readonly Checkpoint[] SpecCheckpoints =
        {
            new Checkpoint { Tag = "A", Camera = new Vector3(-0.048442f, 0.052807f, 0.302998f), Unity = new Vector3(-0.048442f, -0.052807f, 0.302998f) },
            new Checkpoint { Tag = "B", Camera = new Vector3(0.043354f, 0.058993f, 0.301003f), Unity = new Vector3(0.043354f, -0.058993f, 0.301003f) },
            new Checkpoint { Tag = "C", Camera = new Vector3(-0.104064f, -0.020119f, 0.312001f), Unity = new Vector3(-0.104064f, 0.020119f, 0.312001f) },
        };

        private static readonly Checkpoint[] SpecFlowCheckpoints =
        {
            new Checkpoint { Tag = "SF-A", Camera = new Vector3(0.030066f, 0.004843f, 0.001000f), Unity = new Vector3(0.030066f, -0.004843f, 0.001000f), MagnitudeMm = 30.5f },
            new Checkpoint { Tag = "SF-B", Camera = new Vector3(0.037322f, 0.011682f, 0.000000f), Unity = new Vector3(0.037322f, -0.011682f, 0.000000f), MagnitudeMm = 39.1f },
            new Checkpoint { Tag = "SF-C", Camera = new Vector3(0.019906f, 0.005469f, -0.001000f), Unity = new Vector3(0.019906f, -0.005469f, -0.001000f), MagnitudeMm = 20.7f },
        };

        private static readonly Regex FlowCheckLine = new Regex(
            @"^sf-check\s+(\w+).*cam=\(([^)]*)\)\s+unity=\(([^)]*)\)\s+\|SF\|=([\d.]+)mm",
            RegexOptions.Compiled);

        /// <summary>
        /// Converts each position checkpoint's camera XYZ and compares with its Unity XYZ. Uses checkpoints.csv when present,
        /// otherwise the table from the spec. Returns failures; source names where the checkpoints came from.
        /// </summary>
        public static List<string> SelfCheck(string packageDir, out string source)
        {
            var checkpoints = new List<Checkpoint>(SpecCheckpoints);
            source = "spec table";
            string path = Path.Combine(packageDir, "checkpoints.csv");
            var failures = new List<string>();

            if (File.Exists(path))
            {
                checkpoints.Clear();
                source = "checkpoints.csv";
                string[] lines = File.ReadAllLines(path);
                for (int i = 1; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0)
                        continue;
                    string[] c = line.Split(',');
                    if (c.Length != 10)
                    {
                        failures.Add($"checkpoints.csv line {i + 1}: expected 10 columns, got {c.Length}");
                        continue;
                    }
                    try
                    {
                        checkpoints.Add(new Checkpoint
                        {
                            Tag = c[0].Trim(),
                            Camera = new Vector3(ParseFloat(c[4]), ParseFloat(c[5]), ParseFloat(c[6])),
                            Unity = new Vector3(ParseFloat(c[7]), ParseFloat(c[8]), ParseFloat(c[9])),
                        });
                    }
                    catch (FormatException)
                    {
                        failures.Add($"checkpoints.csv line {i + 1}: bad number");
                    }
                }
                if (checkpoints.Count == 0)
                    failures.Add("checkpoints.csv has no rows");
            }

            foreach (var cp in checkpoints)
            {
                Vector3 converted = CameraFrame.ToUnity(cp.Camera.x, cp.Camera.y, cp.Camera.z);
                if (!CameraFrame.Near(converted, cp.Unity, CheckTolerance))
                    failures.Add($"{cp.Tag}: converted {Format(converted)} != {Format(cp.Unity)}");
            }
            return failures;
        }

        /// <summary>
        /// Same check for scene-flow vectors, plus |SF| against the stated millimetres. Uses the sf-check lines in meta.txt
        /// when present, otherwise the table from the spec.
        /// </summary>
        public static List<string> FlowSelfCheck(string packageDir, out string source)
        {
            var checkpoints = new List<Checkpoint>(SpecFlowCheckpoints);
            source = "spec table";
            var failures = new List<string>();
            string path = Path.Combine(packageDir, "meta.txt");

            if (File.Exists(path))
            {
                var fromMeta = new List<Checkpoint>();
                foreach (string raw in File.ReadAllLines(path))
                {
                    var m = FlowCheckLine.Match(raw.Trim());
                    if (!m.Success)
                        continue;
                    try
                    {
                        fromMeta.Add(new Checkpoint
                        {
                            Tag = "SF-" + m.Groups[1].Value,
                            Camera = ParseVector(m.Groups[2].Value),
                            Unity = ParseVector(m.Groups[3].Value),
                            MagnitudeMm = ParseFloat(m.Groups[4].Value),
                        });
                    }
                    catch (FormatException)
                    {
                        failures.Add("meta.txt: bad number in line: " + raw.Trim());
                    }
                }
                if (fromMeta.Count > 0)
                {
                    checkpoints = fromMeta;
                    source = "meta.txt";
                }
            }

            foreach (var cp in checkpoints)
            {
                Vector3 converted = CameraFrame.ToUnity(cp.Camera.x, cp.Camera.y, cp.Camera.z);
                if (!CameraFrame.Near(converted, cp.Unity, CheckTolerance))
                    failures.Add($"{cp.Tag}: converted {Format(converted)} != {Format(cp.Unity)}");
                float magnitudeMm = converted.magnitude * 1000f;
                if (Mathf.Abs(magnitudeMm - cp.MagnitudeMm) > MagnitudeToleranceMm)
                    failures.Add($"{cp.Tag}: |SF| {magnitudeMm:F2} mm != {cp.MagnitudeMm:F1} mm");
            }
            return failures;
        }

        public static string Format(Vector3 v)
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:F6}, {1:F6}, {2:F6})", v.x, v.y, v.z);
        }

        private static Vector3 ParseVector(string s)
        {
            string[] c = s.Split(',');
            if (c.Length != 3)
                throw new FormatException();
            return new Vector3(ParseFloat(c[0]), ParseFloat(c[1]), ParseFloat(c[2]));
        }

        private static float ParseFloat(string s)
        {
            return float.Parse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        private static int ParseInt(string s, string field, int lineNumber)
        {
            if (!int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                throw new AlarmPackageException($"frames.csv line {lineNumber}: bad {field} '{s}'");
            return v;
        }

        private static double ParseDouble(string s, string field, int lineNumber)
        {
            if (!double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                throw new AlarmPackageException($"frames.csv line {lineNumber}: bad {field} '{s}'");
            return v;
        }
    }
}
