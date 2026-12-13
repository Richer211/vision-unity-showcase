using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Showcase.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace Showcase.PuzzleBot
{
    /// <summary>
    /// Replays the PuzzleBot odometry poses: trajectory line, loop line, start/end markers,
    /// a car driven by stamp interpolation, orbit/top/chase cameras, HUD and keyboard.
    /// </summary>
    public class TrajectoryReplay : MonoBehaviour
    {
        private enum ViewMode { Orbit, Top, Chase }

        [SerializeField] private string poseFileName = "rtabmap_20261130_224838_poses.txt";
        [SerializeField] private Material solidMaterial;
        [SerializeField] private Material lineMaterial;
        [SerializeField] private int loopNodeA = 21;
        [SerializeField] private int loopNodeB = 183;
        [SerializeField] private float lineWidth = 0.02f;
        [SerializeField] private Vector3 chaseOffset = new Vector3(0f, 0.35f, -0.8f);
        [SerializeField] private float chaseLookAhead = 1.0f;

        private static readonly float[] SpeedOptions = { 1f, 5f, 10f, 30f };
        private static readonly KeyCode[] SpeedKeys = { KeyCode.Alpha1, KeyCode.Alpha5, KeyCode.Alpha0, KeyCode.Alpha3 };

        private readonly PlaybackClock clock = new PlaybackClock(SpeedOptions, 10f);
        private List<PoseSample> samples;
        private Bounds pathBounds;
        private Transform car;
        private Camera orbitCamera;
        private Camera topCamera;
        private Camera chaseCamera;
        private ViewMode view = ViewMode.Orbit;
        private string selfCheckLine;

        private Hud hud;
        private Text statusText;
        private Text errorText;
        private Button playButton;
        private Button cameraButton;
        private readonly Button[] speedButtons = new Button[SpeedOptions.Length];

        private void Start()
        {
            BuildHud();
            CreateCameras();

            string path = Path.Combine(Application.streamingAssetsPath, poseFileName);
            try
            {
                samples = PoseFile.Load(path);
            }
            catch (PoseFileException e)
            {
                ShowError(e.Message);
                return;
            }

            var failures = PoseFile.SelfCheck(samples);
            if (failures.Count == 0)
            {
                selfCheckLine = "Self-check: PASS (nodes 1, 21, 183)";
                Debug.Log("[PuzzleBot] Self-check PASS: nodes 1, 21, 183 match the spec within 1e-4.");
            }
            else
            {
                selfCheckLine = "Self-check: FAIL\n" + string.Join("\n", failures);
                foreach (var f in failures)
                    Debug.LogError("[PuzzleBot] Self-check FAIL: " + f);
            }
            Debug.Log($"[PuzzleBot] Loaded {samples.Count} poses, path length {PoseFile.PathLength(samples):F3} m, " +
                      $"stamp {samples[0].Stamp:F3} .. {samples[samples.Count - 1].Stamp:F3} s");

            BuildScene();
            clock.SetRange(samples[0].Stamp, samples[samples.Count - 1].Stamp);
            ApplyPose();
            clock.Play();
        }

        private void Update()
        {
            if (samples == null)
                return;

            HandleKeys();
            clock.Tick(Time.deltaTime);
            ApplyPose();
            UpdateTopCamera();
            UpdateHud();
        }

        private void LateUpdate()
        {
            if (car == null || view != ViewMode.Chase)
                return;
            chaseCamera.transform.position = car.position + car.rotation * chaseOffset;
            chaseCamera.transform.LookAt(car.position + car.forward * chaseLookAhead);
        }

        private void HandleKeys()
        {
            if (Input.GetKeyDown(KeyCode.Space))
                clock.TogglePlay();
            if (Input.GetKeyDown(KeyCode.R))
                clock.Restart();
            if (Input.GetKeyDown(KeyCode.C))
                NextView();
            for (int i = 0; i < SpeedKeys.Length; i++)
            {
                if (Input.GetKeyDown(SpeedKeys[i]))
                    clock.SetSpeed(SpeedOptions[i]);
            }
        }

        private int CurrentIndex()
        {
            double stamp = clock.Stamp;
            int lo = 0, hi = samples.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (samples[mid].Stamp <= stamp)
                    lo = mid;
                else
                    hi = mid - 1;
            }
            return lo;
        }

        private void ApplyPose()
        {
            int i = CurrentIndex();
            if (i >= samples.Count - 1)
            {
                car.SetPositionAndRotation(samples[i].Position, samples[i].Rotation);
                return;
            }
            var a = samples[i];
            var b = samples[i + 1];
            float t = (float)((clock.Stamp - a.Stamp) / (b.Stamp - a.Stamp));
            car.SetPositionAndRotation(Vector3.Lerp(a.Position, b.Position, t), Quaternion.Slerp(a.Rotation, b.Rotation, t));
        }

        private void BuildScene()
        {
            if (lineMaterial == null)
                lineMaterial = new Material(Shader.Find("Sprites/Default"));
            if (solidMaterial == null)
                solidMaterial = new Material(Shader.Find("Standard"));

            var positions = new Vector3[samples.Count];
            for (int i = 0; i < samples.Count; i++)
                positions[i] = samples[i].Position;
            pathBounds = new Bounds(positions[0], Vector3.zero);
            foreach (var p in positions)
                pathBounds.Encapsulate(p);

            var trajectory = CreateLine("Trajectory", lineMaterial, new Color(0.2f, 0.9f, 1f), positions);
            trajectory.numCornerVertices = 2;

            var loopPositions = new[]
            {
                samples[PoseFile.IndexOf(samples, loopNodeA)].Position,
                samples[PoseFile.IndexOf(samples, loopNodeB)].Position,
            };
            var loop = CreateLine($"Loop {loopNodeB}-{loopNodeA}", lineMaterial, new Color(1f, 0.15f, 0.15f), loopPositions);
            loop.sortingOrder = 1;

            CreateMarker("Start (node 1)", samples[PoseFile.IndexOf(samples, 1)].Position, new Color(0.2f, 0.85f, 0.3f));
            CreateMarker("End (node 184)", samples[PoseFile.IndexOf(samples, 184)].Position, new Color(1f, 0.85f, 0.1f));

            car = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            car.name = "Car";
            car.localScale = new Vector3(0.15f, 0.08f, 0.22f);
            Destroy(car.GetComponent<Collider>());
            Paint(car, new Color(0.95f, 0.45f, 0.15f));

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane).transform;
            ground.name = "Reference Ground";
            Destroy(ground.GetComponent<Collider>());
            ground.position = new Vector3(pathBounds.center.x, pathBounds.min.y - 0.06f, pathBounds.center.z);
            float groundSize = Mathf.Max(pathBounds.size.x, pathBounds.size.z) + 1.5f;
            ground.localScale = new Vector3(groundSize / 10f, 1f, groundSize / 10f);
            Paint(ground, new Color(0.42f, 0.43f, 0.42f));

            topCamera.transform.position = pathBounds.center + Vector3.up * 10f;
            topCamera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            UpdateTopCamera();

            float span = Mathf.Max(pathBounds.size.x, pathBounds.size.z);
            orbitCamera.GetComponent<OrbitCamera>().Configure(pathBounds.center, span * 1.3f + 0.5f, -35f, 35f);
        }

        private LineRenderer CreateLine(string name, Material material, Color color, Vector3[] positions)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.widthMultiplier = lineWidth;
            line.startColor = color;
            line.endColor = color;
            line.positionCount = positions.Length;
            line.SetPositions(positions);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private void CreateMarker(string name, Vector3 position, Color color)
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
            marker.name = name;
            marker.position = position;
            marker.localScale = Vector3.one * 0.08f;
            Destroy(marker.GetComponent<Collider>());
            Paint(marker, color);
        }

        private void Paint(Transform target, Color color)
        {
            var meshRenderer = target.GetComponent<Renderer>();
            var material = new Material(solidMaterial) { color = color };
            material.SetFloat("_Glossiness", 0.15f);
            meshRenderer.sharedMaterial = material;
        }

        private void CreateCameras()
        {
            orbitCamera = CreateCamera("Orbit Camera");
            orbitCamera.gameObject.AddComponent<OrbitCamera>();
            topCamera = CreateCamera("Top Camera");
            topCamera.orthographic = true;
            topCamera.orthographicSize = 1.5f;
            chaseCamera = CreateCamera("Chase Camera");
            SetView(ViewMode.Orbit);
        }

        private static Camera CreateCamera(string name)
        {
            var cam = new GameObject(name).AddComponent<Camera>();
            cam.clearFlags = RenderSettings.skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.1f, 0.11f, 0.13f);
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 100f;
            return cam;
        }

        private void UpdateTopCamera()
        {
            float aspect = Mathf.Max(topCamera.aspect, 0.1f);
            float halfZ = pathBounds.extents.z;
            float halfX = pathBounds.extents.x / aspect;
            topCamera.orthographicSize = Mathf.Max(halfZ, halfX) * 1.15f + 0.15f;
        }

        private void NextView()
        {
            SetView((ViewMode)(((int)view + 1) % 3));
        }

        private void SetView(ViewMode mode)
        {
            view = mode;
            orbitCamera.enabled = mode == ViewMode.Orbit;
            orbitCamera.GetComponent<OrbitCamera>().enabled = mode == ViewMode.Orbit;
            topCamera.enabled = mode == ViewMode.Top;
            chaseCamera.enabled = mode == ViewMode.Chase;
            LateUpdate();
        }

        private void BuildHud()
        {
            hud = Hud.Create("HUD");

            hud.AddText("Info", new Vector2(0, 1), new Vector2(24, -20), new Vector2(720, 200), 26, Color.white, TextAnchor.UpperLeft).text =
                "PuzzleBot trajectory replay\n" +
                "70 poses, path 5.14 m\n" +
                "Odometry poses, not optimized\n" +
                "Loop: node 183 \u2014 node 21";

            statusText = hud.AddText("Status", new Vector2(1, 1), new Vector2(-24, -20), new Vector2(720, 320), 26, Color.white, TextAnchor.UpperRight);

            errorText = hud.AddText("Error", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400, 400), 34, Hud.ErrorColor, TextAnchor.MiddleCenter);

            hud.AddText("Keys", new Vector2(1, 0), new Vector2(-24, 100), new Vector2(900, 40), 20, new Color(1, 1, 1, 0.7f), TextAnchor.LowerRight).text =
                "Orbit view: left drag rotate, right drag pan, scroll zoom\n" +
                "Space play/pause   R restart   C camera   1 / 5 / 0 / 3 speed";

            playButton = hud.AddButton("Pause", 140, () => clock.TogglePlay());
            hud.AddButton("Restart", 140, () => clock.Restart());
            for (int i = 0; i < SpeedOptions.Length; i++)
            {
                float speed = SpeedOptions[i];
                speedButtons[i] = hud.AddButton(PlaybackClock.SpeedLabel(speed), 90, () => clock.SetSpeed(speed));
            }
            cameraButton = hud.AddButton("Camera: Orbit", 200, NextView);
        }

        private void UpdateHud()
        {
            var current = samples[CurrentIndex()];
            string state = clock.Playing ? "Playing" : (clock.AtEnd ? "Finished" : "Paused");
            string cameraName = view.ToString();

            statusText.text = string.Format(CultureInfo.InvariantCulture,
                "{0}\nStamp: {1:F3} s\nNode: {2}\nSpeed: {3}\nCamera: {4}\n{5}",
                state, clock.Stamp, current.Id, PlaybackClock.SpeedLabel(clock.Speed), cameraName, selfCheckLine);

            Hud.SetLabel(playButton, clock.Playing ? "Pause" : "Play");
            Hud.SetLabel(cameraButton, "Camera: " + cameraName);
            for (int i = 0; i < SpeedOptions.Length; i++)
                Hud.SetActive(speedButtons[i], Mathf.Approximately(clock.Speed, SpeedOptions[i]));
        }

        private void ShowError(string message)
        {
            errorText.text = "Cannot start replay:\n" + message;
            statusText.text = "Camera: " + view;
            Debug.LogError("[PuzzleBot] " + message);
        }
    }
}
