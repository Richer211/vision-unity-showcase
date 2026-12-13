using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Showcase.Shared;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Showcase.Degraf
{
    /// <summary>
    /// Replays the Degraf alarm package: one point cloud per pair, stepped by stamp, with IDLE/MOVING and MAIN box on the HUD.
    /// The scene-flow overlay recolors points by |SF| and draws this pair's displacement arrows; nothing is recomputed here.
    /// </summary>
    public class AlarmCloudReplay : MonoBehaviour
    {
        private enum ViewMode { Orbit, Overview, Closeup }

        private const string PackageFolder = "Degraf/seq_belt_keychain_alarm";
        private const float FlowFullScaleMm = 40f;
        private const float ArrowMinMm = 20f;
        private const int ArrowStride = 32;
        private const float ArrowScale = 3f;

        [SerializeField] private Material pointMaterial;

        private static readonly float[] SpeedOptions = { 0.5f, 1f, 2f, 4f };
        private static readonly KeyCode[] SpeedKeys = { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4 };
        private static readonly Color MovingColor = new Color(1f, 0.38f, 0.15f);
        private static readonly Color IdleColor = new Color(0.25f, 0.9f, 0.35f);
        private static readonly Color32 FlowZeroColor = new Color32(35, 36, 42, 255);
        private static readonly Color32 FlowMidColor = new Color32(190, 40, 25, 255);
        private static readonly Color32 FlowFullColor = new Color32(255, 215, 70, 255);
        private static readonly Color32 ArrowColor = new Color32(0, 230, 255, 255);

        private readonly PlaybackClock clock = new PlaybackClock(SpeedOptions, 2f);
        private string packageDir;
        private List<AlarmFrame> frames;
        private readonly CloudBuffer cloud = new CloudBuffer();
        private Color32[] flowColors = new Color32[0];
        private Mesh mesh;
        private int[] indices;
        private int shownIndex = -1;
        private bool flowOn;
        private Mesh arrowMesh;
        private GameObject arrowObject;
        private readonly List<Vector3> arrowVertices = new List<Vector3>();
        private readonly List<Color32> arrowColors = new List<Color32>();
        private readonly List<int> arrowIndices = new List<int>();
        private int arrowCount;
        private Camera viewCamera;
        private OrbitCamera orbit;
        private ViewMode view = ViewMode.Orbit;
        private Vector3 cloudCenter = new Vector3(0f, 0f, 0.5f);
        private float cloudSpan = 0.5f;
        private string selfCheckLine;

        private Hud hud;
        private Text alarmText;
        private Text statusText;
        private Text errorText;
        private Button playButton;
        private Button cameraButton;
        private Button flowButton;
        private readonly Button[] speedButtons = new Button[SpeedOptions.Length];

        private void Start()
        {
            BuildHud();
            CreateCamera();

            packageDir = Path.Combine(Application.streamingAssetsPath, PackageFolder);
            var loadTimer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                frames = AlarmPackage.Load(packageDir);
            }
            catch (AlarmPackageException e)
            {
                ShowError(e.Message);
                return;
            }

            var failures = AlarmPackage.SelfCheck(packageDir, out string source);
            var flowFailures = AlarmPackage.FlowSelfCheck(packageDir, out string flowSource);
            failures.AddRange(flowFailures);
            if (failures.Count == 0)
            {
                selfCheckLine = $"Self-check: PASS (A, B, C from {source}; SF-A, B, C from {flowSource})";
                Debug.Log($"[Degraf] Self-check PASS: checkpoints A, B, C from {source} and SF-A, B, C from {flowSource} convert within 1e-4 m.");
            }
            else
            {
                selfCheckLine = "Self-check: FAIL\n" + string.Join("\n", failures);
                foreach (var f in failures)
                    Debug.LogError("[Degraf] Self-check FAIL: " + f);
            }

            CreateCloud();
            if (!ShowFrame(0))
                return;
            FrameCloud();
            Debug.Log($"[Degraf] Validated {frames.Count} frames and decoded the first in {loadTimer.Elapsed.TotalSeconds:F2} s, " +
                      $"stamp {frames[0].Stamp:F3} .. {frames[frames.Count - 1].Stamp:F3} s");

            clock.SetRange(frames[0].Stamp, frames[frames.Count - 1].Stamp);
            clock.Play();
        }

        private void Update()
        {
            if (frames == null)
                return;

            HandleKeys();
            clock.Tick(Time.deltaTime);
            if (!ShowFrame(CurrentIndex()))
                return;
            UpdateHud();
        }

        private void HandleKeys()
        {
            if (Input.GetKeyDown(KeyCode.Space))
                clock.TogglePlay();
            if (Input.GetKeyDown(KeyCode.R))
                clock.Restart();
            if (Input.GetKeyDown(KeyCode.C))
                NextView();
            if (Input.GetKeyDown(KeyCode.V))
                ToggleFlow();
            for (int i = 0; i < SpeedKeys.Length; i++)
            {
                if (Input.GetKeyDown(SpeedKeys[i]))
                    clock.SetSpeed(SpeedOptions[i]);
            }
        }

        private int CurrentIndex()
        {
            double stamp = clock.Stamp;
            int index = 0;
            for (int i = 1; i < frames.Count; i++)
            {
                if (frames[i].Stamp <= stamp)
                    index = i;
                else
                    break;
            }
            return index;
        }

        private void CreateCloud()
        {
            int maxPoints = 0;
            foreach (var f in frames)
                maxPoints = Mathf.Max(maxPoints, f.PointCount);
            indices = new int[maxPoints];
            for (int i = 0; i < maxPoints; i++)
                indices[i] = i;
            flowColors = new Color32[maxPoints];

            var material = pointMaterial != null ? pointMaterial : new Material(Shader.Find("Showcase/VertexColorPoints"));

            mesh = new Mesh { name = "Alarm Cloud", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            var go = new GameObject("Point Cloud", typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = go.GetComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;

            var arrowMaterial = new Material(material) { renderQueue = (int)RenderQueue.Overlay };
            arrowMaterial.SetFloat("_ZTest", (float)CompareFunction.Always);
            arrowMesh = new Mesh { name = "Scene Flow Arrows", indexFormat = IndexFormat.UInt32 };
            arrowMesh.MarkDynamic();
            arrowObject = new GameObject("Scene Flow Arrows", typeof(MeshFilter), typeof(MeshRenderer));
            arrowObject.GetComponent<MeshFilter>().sharedMesh = arrowMesh;
            var arrowRenderer = arrowObject.GetComponent<MeshRenderer>();
            arrowRenderer.sharedMaterial = arrowMaterial;
            arrowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            arrowRenderer.receiveShadows = false;
            arrowObject.SetActive(false);
        }

        /// <summary>Decodes and shows a frame if it is not already shown. Returns false after a decode error.</summary>
        private bool ShowFrame(int index)
        {
            if (index == shownIndex)
                return true;
            try
            {
                AlarmPackage.LoadCloud(packageDir, frames[index], cloud);
            }
            catch (AlarmPackageException e)
            {
                ShowError(e.Message);
                frames = null;
                return false;
            }
            shownIndex = index;
            ApplyCloud();
            return true;
        }

        private void ApplyCloud()
        {
            int n = cloud.Count;
            mesh.Clear();
            mesh.SetVertices(cloud.Points, 0, n);
            if (flowOn)
            {
                ColorByFlow();
                mesh.SetColors(flowColors, 0, n);
            }
            else
            {
                mesh.SetColors(cloud.Colors, 0, n);
            }
            mesh.SetIndices(indices, 0, n, MeshTopology.Points, 0, true);

            arrowObject.SetActive(flowOn);
            if (flowOn)
                BuildArrows();
        }

        private void ColorByFlow()
        {
            for (int i = 0; i < cloud.Count; i++)
            {
                float t = Mathf.Clamp01(cloud.Flow[i].magnitude * 1000f / FlowFullScaleMm);
                flowColors[i] = t < 0.5f
                    ? Color32.Lerp(FlowZeroColor, FlowMidColor, t * 2f)
                    : Color32.Lerp(FlowMidColor, FlowFullColor, (t - 0.5f) * 2f);
            }
        }

        /// <summary>
        /// One arrow for every ArrowStride-th point with |SF| at or above ArrowMinMm, from the point to point + flow * ArrowScale.
        /// Arrows describe this pair only; they are rebuilt per frame and never linked across frames.
        /// </summary>
        private void BuildArrows()
        {
            arrowVertices.Clear();
            arrowColors.Clear();
            arrowIndices.Clear();
            arrowCount = 0;
            int candidates = 0;
            float minMeters = ArrowMinMm / 1000f;

            for (int i = 0; i < cloud.Count; i++)
            {
                Vector3 flow = cloud.Flow[i];
                if (flow.magnitude < minMeters)
                    continue;
                if (candidates++ % ArrowStride != 0)
                    continue;

                Vector3 start = cloud.Points[i];
                Vector3 shaft = flow * ArrowScale;
                Vector3 tip = start + shaft;
                Vector3 dir = shaft.normalized;
                Vector3 side = Vector3.Cross(dir, Vector3.forward);
                if (side.sqrMagnitude < 1e-4f)
                    side = Vector3.Cross(dir, Vector3.up);
                side.Normalize();
                float head = shaft.magnitude * 0.25f;

                AddLine(start, tip);
                AddLine(tip, tip - dir * head + side * head * 0.5f);
                AddLine(tip, tip - dir * head - side * head * 0.5f);
                arrowCount++;
            }

            arrowMesh.Clear();
            arrowMesh.SetVertices(arrowVertices);
            arrowMesh.SetColors(arrowColors);
            arrowMesh.SetIndices(arrowIndices, MeshTopology.Lines, 0, true);
        }

        private void AddLine(Vector3 a, Vector3 b)
        {
            arrowIndices.Add(arrowVertices.Count);
            arrowVertices.Add(a);
            arrowIndices.Add(arrowVertices.Count);
            arrowVertices.Add(b);
            arrowColors.Add(ArrowColor);
            arrowColors.Add(ArrowColor);
        }

        private void ToggleFlow()
        {
            flowOn = !flowOn;
            if (frames != null && shownIndex >= 0)
                ApplyCloud();
        }

        private void CreateCamera()
        {
            viewCamera = new GameObject("View Camera").AddComponent<Camera>();
            viewCamera.clearFlags = CameraClearFlags.SolidColor;
            viewCamera.backgroundColor = new Color(0.3f, 0.32f, 0.36f);
            viewCamera.nearClipPlane = 0.01f;
            viewCamera.farClipPlane = 50f;
            viewCamera.fieldOfView = 60f;
            orbit = viewCamera.gameObject.AddComponent<OrbitCamera>();
            orbit.MinDistance = 0.05f;
            orbit.MaxDistance = 6f;
            SetView(ViewMode.Orbit);
        }

        /// <summary>
        /// Aims all views at the bulk of the shown cloud. Uses the 2nd-98th percentile box so stray far points do not pull the view away.
        /// </summary>
        private void FrameCloud()
        {
            int n = cloud.Count;
            var xs = new float[n];
            var ys = new float[n];
            var zs = new float[n];
            for (int i = 0; i < n; i++)
            {
                xs[i] = cloud.Points[i].x;
                ys[i] = cloud.Points[i].y;
                zs[i] = cloud.Points[i].z;
            }
            System.Array.Sort(xs);
            System.Array.Sort(ys);
            System.Array.Sort(zs);
            int lo = n * 2 / 100;
            int hi = n * 98 / 100;
            var min = new Vector3(xs[lo], ys[lo], zs[lo]);
            var max = new Vector3(xs[hi], ys[hi], zs[hi]);
            cloudCenter = (min + max) * 0.5f;
            cloudSpan = Mathf.Max(max.x - min.x, max.y - min.y, 0.1f);
            orbit.Configure(cloudCenter, cloudSpan * 1.5f, -35f, 30f);
            SetView(view);
        }

        private void NextView()
        {
            SetView((ViewMode)(((int)view + 1) % 3));
        }

        private void SetView(ViewMode mode)
        {
            view = mode;
            orbit.enabled = mode == ViewMode.Orbit;
            if (mode == ViewMode.Overview)
                PlaceCamera(cloudSpan * 1.4f, -20f, 20f);
            else if (mode == ViewMode.Closeup)
                PlaceCamera(cloudSpan * 0.85f, 15f, 12f);
        }

        private void PlaceCamera(float distance, float yaw, float pitch)
        {
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            viewCamera.transform.SetPositionAndRotation(cloudCenter + rotation * new Vector3(0f, 0f, -distance), rotation);
        }

        private void BuildHud()
        {
            hud = Hud.Create("HUD");

            hud.AddText("Info", new Vector2(0, 1), new Vector2(24, -20), new Vector2(760, 200), 26, Color.white, TextAnchor.UpperLeft).text =
                "Degraf alarm cloud replay\n" +
                "46 pairs, seq_belt_keychain\n" +
                "Alarm cloud replay (Degraf/InterpoNet + motion_alarm)\n" +
                "Not live RealSense";

            alarmText = hud.AddText("Alarm", new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(600, 110), 84, MovingColor, TextAnchor.UpperCenter);
            alarmText.fontStyle = FontStyle.Bold;

            statusText = hud.AddText("Status", new Vector2(1, 1), new Vector2(-24, -20), new Vector2(900, 460), 26, Color.white, TextAnchor.UpperRight);

            errorText = hud.AddText("Error", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400, 400), 34, Hud.ErrorColor, TextAnchor.MiddleCenter);

            hud.AddText("Keys", new Vector2(1, 0), new Vector2(-24, 100), new Vector2(1000, 40), 20, new Color(1, 1, 1, 0.7f), TextAnchor.LowerRight).text =
                "Orbit view: left drag rotate, right drag pan, scroll zoom\n" +
                "Space play/pause   R restart   C camera   V scene flow   1 / 2 / 3 / 4 speed";

            playButton = hud.AddButton("Pause", 140, () => clock.TogglePlay());
            hud.AddButton("Restart", 140, () => clock.Restart());
            for (int i = 0; i < SpeedOptions.Length; i++)
            {
                float speed = SpeedOptions[i];
                speedButtons[i] = hud.AddButton(PlaybackClock.SpeedLabel(speed), 90, () => clock.SetSpeed(speed));
            }
            cameraButton = hud.AddButton("Camera: Orbit", 240, NextView);
            flowButton = hud.AddButton("Scene flow", 180, ToggleFlow);
        }

        private void UpdateHud()
        {
            var f = frames[shownIndex];
            string state = clock.Playing ? "Playing" : (clock.AtEnd ? "Finished" : "Paused");
            string cameraName = view.ToString();
            string mainBox = f.BlobCount >= 1
                ? string.Format(CultureInfo.InvariantCulture, "MAIN box {0},{1},{2},{3} area={4} mean|SF|={5:0.0}mm",
                    f.BlobX, f.BlobY, f.BlobW, f.BlobH, f.BlobArea, f.BlobSfMm)
                : "MAIN box: none";
            string flowLine = flowOn
                ? string.Format(CultureInfo.InvariantCulture,
                    "Scene flow ON  |SF| full scale {0:0} mm\narrows: {1} (|SF| >= {2:0} mm, 1 in {3}, x{4:0})",
                    FlowFullScaleMm, arrowCount, ArrowMinMm, ArrowStride, ArrowScale)
                : "Scene flow OFF (V)";

            alarmText.text = f.Status;
            alarmText.color = f.Status == "MOVING" ? MovingColor : IdleColor;

            statusText.text = string.Format(CultureInfo.InvariantCulture,
                "{0}\nid: {1} / {2}\nstamp: {3:F3} s\nstatus: {4}\nblob_sf_mm: {5:0.0}\nn_points: {6}\n{7}\nSpeed: {8}\nCamera: {9}\n{10}\n{11}",
                state, f.Id, frames.Count, clock.Stamp, f.Status, f.BlobSfMm, f.PointCount, mainBox,
                PlaybackClock.SpeedLabel(clock.Speed), cameraName, flowLine, selfCheckLine);

            Hud.SetLabel(playButton, clock.Playing ? "Pause" : "Play");
            Hud.SetLabel(cameraButton, "Camera: " + cameraName);
            Hud.SetActive(flowButton, flowOn);
            for (int i = 0; i < SpeedOptions.Length; i++)
                Hud.SetActive(speedButtons[i], Mathf.Approximately(clock.Speed, SpeedOptions[i]));
        }

        private void ShowError(string message)
        {
            errorText.text = "Cannot start replay:\n" + message;
            alarmText.text = "";
            statusText.text = "Camera: " + view;
            Debug.LogError("[Degraf] " + message);
        }
    }
}
