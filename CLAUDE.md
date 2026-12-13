# Notes for Claude

- Unity 6.7 LTS, URP, Input System. Game code lives in `Assets/_Project` under the `GTR` namespace.
- Runtime code: `GTR.Runtime` assembly. Editor tools: `GTR.Editor` assembly.
- The Unity editor can't run in the cloud environment, so code is not compiled before review.
  Keep APIs to well-known Unity 6 ones (e.g. `Rigidbody.linearVelocity`, `PhysicsMaterial`), and
  say plainly in PRs that changes are untested until opened in Unity.
- Prefer building scenes and test content from editor scripts (see `TestSceneBuilder`) over
  hand-editing `.unity`/`.prefab` YAML.
- Cars, tracks and brands are fictional. Don't use real manufacturer names or another game's branding.
- Vehicles read driver commands through `GTR.Input.IDriverInput`, so player, AI and wheel input are interchangeable.
- Phases are in `docs/ROADMAP.md`.
