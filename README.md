# Vision Unity Showcase

Unity 6 viewers for two offline computer-vision projects. Each scene replays data exported by its source project; nothing is recomputed in Unity.

| Scene | Source project | What it shows |
|-------|----------------|---------------|
| `PuzzleBotTrajectory` | [puzzlebot-rgbd-slam](https://github.com/Richer211/puzzlebot-rgbd-slam) | RTAB-Map trajectory of a PuzzleBot robot loop, with the loop closure |
| `DegrafAlarmCloud` | [DegrafFlowGPU](https://github.com/Richer211/DegrafFlowGPU) | RealSense conveyor point clouds with IDLE/MOVING alarm and scene-flow arrows |

The two scenes are independent and share only small helpers (HUD, orbit camera, playback clock).

## PuzzleBot trajectory replay

![PuzzleBot trajectory replay](docs/media/puzzlebot_trajectory.gif)

- 70 linked poses from `rtabmap_20261130_224838_poses.txt`, path 5.14 m over ~202 s.
- Cyan line is the trajectory, the short red link is the loop closure (node 183 matched to node 21). Green sphere is the start, yellow is the end.
- A box stands in for the robot and follows the poses in time.
- Self-check on load compares nodes 1, 21 and 183 against the reference values.

## Degraf alarm point-cloud replay

![Degraf alarm cloud replay](docs/media/degraf_alarm_cloud.gif)

- 46 frame pairs of `seq_belt_keychain`, a keychain riding a conveyor belt toward a metal box.
- Each pair is one RealSense point cloud (~190k points) with the `IDLE` / `MOVING` status from Degraf `motion_alarm`. MOVING regions are tinted warm and the MAIN box is listed on the HUD.
- **Scene flow overlay** (`V`, off by default): points are colored by |SF| (full scale 40 mm) and arrows show each point's 3D displacement for that pair. The export keeps scene flow only on objects carried by the belt, so IDLE frames show no arrows.
- Arrows describe one pair only; they are not linked into cross-frame tracks.
- Replay of an exported sample, not live RealSense.

## Running

1. Install Unity **6000.3.30f1** (Unity 6.3 LTS) with Unity Hub.
2. Clone this repo and open the folder in Unity Hub.
3. Open a scene and press Play:
   - `Assets/PuzzleBot/Scenes/PuzzleBotTrajectory.unity`
   - `Assets/Degraf/Scenes/DegrafAlarmCloud.unity`

The sample data is included under `Assets/StreamingAssets/` (~209 MB, mostly the Degraf point clouds).

### Controls

| Input | Action |
|-------|--------|
| Left drag | Orbit the camera |
| Right / middle drag | Pan |
| Scroll | Zoom |
| `Space` | Play / pause |
| `R` | Restart |
| `C` | Cycle camera views |
| `1`–`4` (Degraf) / `1` `5` `0` `3` (PuzzleBot) | Playback speed |
| `V` (Degraf) | Toggle scene-flow overlay |

The HUD buttons do the same.

## Data

Both exports use the camera frame (x right, y down, z forward, meters). Unity converts with `ux = x, uy = -y, uz = z`; quaternions become `(-qx, qy, -qz, qw)`. Scene flow is converted the same way as positions.

| Path | Content |
|------|---------|
| `Assets/StreamingAssets/rtabmap_20261130_224838_poses.txt` | RTAB-Map poses: `id stamp x y z qx qy qz qw` |
| `Assets/StreamingAssets/Degraf/seq_belt_keychain_alarm/frames.csv` | One row per pair: stamp, status, MAIN box, point count |
| `.../clouds/NNNN.ply` | Binary PLY, 27 bytes per point: `float x y z`, `uchar r g b`, `float sf_x sf_y sf_z` |
| `.../meta.txt`, `checkpoints.csv` | Export notes and the self-check reference points |

To replace the Degraf sample, copy a new export folder over `seq_belt_keychain_alarm/`. The viewer validates the header, row count and file sizes on load and reports the first problem on screen.

## Repository layout

| Path | Description |
|------|-------------|
| `Assets/PuzzleBot/` | Trajectory scene and scripts |
| `Assets/Degraf/` | Alarm point-cloud scene and scripts |
| `Assets/Shared/` | HUD, orbit camera, playback clock, camera-frame conversion, point shader |
| `Assets/Editor/ShowcaseSceneBuilder.cs` | Menu **Showcase > Rebuild Scenes** regenerates both scenes |
| `docs/media/` | README animations |
