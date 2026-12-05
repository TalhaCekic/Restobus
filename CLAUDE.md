# Restobus

Online co-op bus-restaurant game. Solo developer (Talha). Reply to him in Turkish.

## Engine
- Unity **6000.6.12f1** (Unity 6.6). Move to 6.7 LTS when it ships (`unity projects upgrade`).
- Render pipeline: **URP** (template `com.unity.template.urp-blank`). No HDRP, no Built-in.
- Input: new Input System (`Assets/InputSystem_Actions.inputactions`).
- Editor control: official Unity CLI (`unity`) + `com.unity.pipeline` package. Prefer CLI commands; the official `unity-editor-mcp` is also available. Never run a second Unity MCP (CoplayDev, IvanMurzak, CoderGamester) at the same time.

## Folders
All game content lives under `Assets/_Project/`:
- `Scripts/` C# code (subfolders per feature, e.g. `Scripts/Kitchen`, `Scripts/Bus`, `Scripts/Networking`)
- `Prefabs/`, `Scenes/`, `Art/` (models, materials, textures), `Audio/`

Template folders (`Assets/Scenes`, `Assets/Settings`, `Assets/TutorialInfo`) stay where Unity put them; `Assets/Settings` holds the URP assets.

## Code rules
- C#, one namespace root: `Restobus` (e.g. `Restobus.Kitchen`).
- `[SerializeField] private` fields over public fields.
- No magic numbers: tunables go in serialized fields or ScriptableObjects.
- Nothing in `Update` that can be event-driven; cache `GetComponent`, no `Find` or allocations per frame.
- Pool frequently spawned objects (customers, food, particles).
- Movement and timers scale with `Time.deltaTime`.

## Verify after every change
1. `unity recompile --project-path .` must report no errors.
2. Run tests when they exist: `unity test --help` for the EditMode/PlayMode flags.
3. Check the scene still opens and plays for gameplay changes.

## 3D assets
Blender is driven through the `blender` MCP (mcp-for-blender). It can import from Sketchfab, Poly Haven and Poly Pizza. Imported models arrive at arbitrary scale: size them from the bounding box, check licence/attribution before use, export FBX/GLB into `Assets/_Project/Art/`.

## Git
`.gitignore` is the Unity template; `Library/`, `Temp/`, `Logs/`, `UserSettings/` are never committed.
