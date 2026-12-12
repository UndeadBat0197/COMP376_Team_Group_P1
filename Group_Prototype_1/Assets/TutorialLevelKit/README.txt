FOREST TUTORIAL — installation and testing

Requires the existing Unity project from Scenes(1).zip (the source scenes, prefabs, original scripts and installed project packages). Do NOT import the whole archive over your teammates' project. Copy only this TutorialLevelKit folder into Assets/ in that project.

1. Save/commit your current work. Exit Play Mode.
2. Copy TutorialLevelKit to Assets/TutorialLevelKit. Allow Unity to compile.
3. Choose Tools > Forest Tutorial > Build new tutorial scene.
4. The tool copies the platformer scene, reuses its player, Cinemachine camera, rotator, lighting, original platform geometry/material, acorn prefab and crown; it removes old gameplay geometry from the COPY. It reads the reusable thorn source and Max's scene additively, without saving them.
5. Open/save Assets/Scenes/Level-Tutorial-narges.unity (the tool opens it for you). Check the new scene in your active Build Profile Scene List. The editor builder adds it to EditorBuildSettings; custom build profiles can require manual registration. Main_Menu can load Level-Tutorial-narges. Commit Assets/TutorialLevelGenerated including its .meta files, the new scene and the kit scripts.

LEVEL STRUCTURE
Five gameplay sections, seven physical 22.5-unit pipe pieces, four 16-unit gaps. Each gap uses the original platformer disc mesh/material: first disc fixed, second disc rotating. Large beginner-friendly platforms; no required midair reversal.
1. Plain: movement and one exterior acorn.
2. Double hollow: one entrance and one exit hole; two interior acorns; two wide thorn rows.
3. Plain: two low, alternating planks adapted from Max's L_box_Plank1, an exterior acorn.
4. Double hollow: three thorn rows, two interior acorns, entrance + exit. Optional full ring is disabled until carved.
5. Plain: low step from Max's Mush_board (1), final acorn and automatic final bloom near the far end.

HOLES / SAFETY
Opening shape uses the project's existing TreeMeshes.TubeSurface and HoleRim functions and the original bark and wood materials. The original ProBuilder hole prefab is not copied, because its narrow and irregular opening is unsuitable for controlled suction. Each opening is 8 units along Z and about 56 degrees around the cylinder. The entrance is near Z=-15 relative to the double section, the exit at +15. The collision-only safety hatches are active while inside, preventing the fox falling through a rotating hole. Thorns use the original patch collider and damage values; visual meshes are baked per patch to keep each patch removable. Inside platforms are world-fixed. The automatic alignment begins after Z=+11.8, beyond the final default row; do not place thorns in that safe chamber. If you move a hole, update its Section entryZ/exitZ and the corresponding generated mesh, hatches, landing platform and markers. The little rim markers are cues, not trigger objects; the controller tests player proximity and rotation.

CUSTOMIZATION
Forest Tutorial Manager > Sections holds editable references, acorn groups, lengths, hole locations, markers, safety hatches and alignment threshold. Acorns are counted as direct active children of their respective groups. Each uses proximity collection, not the original GoalAcorn/Fruit scripts. For a new acorn, duplicate an existing tutorial acorn under its group. Exterior acorns rotate with their trunks; interior acorns default to the original floor angle. Use the existing Q/E controls and camera. Require Acorns can be unchecked for rapid exploration, but the two hollow sections still must be healed to progress. HealthUI is disabled in this new scene; PlayerHealth and fall/respawn logic are retained. Collected acorns and completed joins survive death; restart reloads the tutorial. The tutorial has its own menu/HUD and does not replace shared GameManagers.cs. Rotation speed is adjustable in Start and Pause menus.

THORN EDITING
Expand THORNS - editable layers in Trunk 02 and Trunk 04. The default rows are carved wide. Each patch has original BoxCollider/ToonHazard and baked child visual(s). Delete whole patches or whole layers. The optional full ring is disabled by default; carve it before enabling and do not overlap entry or exit chambers. New source patches should be copied from a neighboring patch and rotated about the tree axis. No need to run an additional mesh optimizer. Never enable all future maze roots at runtime. The tutorial activates only the current interior.

TESTING SHORTCUTS
In Play Mode, after Start Game, select Forest Tutorial Manager, set Preview Section to 2 or 4, then component context menu > Preview selected trunk (Play Mode). This works from a fresh stage 1 and joins/completes the previous sections. For a separate ending test, restart Play Mode and choose Preview final bloom (Play Mode). Debug commands are editor-only. Check Q/E, approach hole with original upward orientation, pull in, collect the acorns, walk beyond last row, automatic alignment, walk beneath exit, pull out, healed shell, respawn, crossing, overhead join and camera return. Check every maze, especially the new meshes/collider clearances, before committing/publishing. Unity was not available in the authoring environment; no compilation or runtime playtest has been performed. The builder refuses to overwrite an existing output scene or generated asset directory. If a build fails, inspect Console and delete only the incomplete generated scene and Assets/TutorialLevelGenerated before retrying.
