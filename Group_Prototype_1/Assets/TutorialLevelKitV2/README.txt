FOREST TUTORIAL — REVISION 2

INSTALL
Copy the entire TutorialLevelKitV2 folder into Assets. This revision uses uniquely named classes, so the previous tutorial builder and scene can remain untouched.
Tools > Forest Tutorial > Build revised tutorial scene
Output: Assets/Scenes/Level-Tutorial-v2-narges.unity
Generated assets: Assets/TutorialLevelGeneratedV2/ (include .meta files in Git).
The builder refuses to overwrite an existing V2 scene or generated folder.

SOURCE GEOMETRY
Level-ThornFinal-narges.unity: Trunk 02/Original wooden pipes/Wooden pipe 2.
The final thorn scene in the archive has no woodenPipeWithHole prefab instance, so the holed mesh is copied from narges/reusableLater.unity, 01 - woodenPipeWithHole (same original pipe family). Original meshes and materials are preserved, with independent persistent copies. Diameter 22.5 -> 18, axial length unchanged at 22.5. The original hole rim is at x=.43,z=6.5 before scaling. One copy faces the other direction along the axis to place the entry near the start.
Level-platformerFinal-narges.unity: original disc mesh/material; extended varied gaps of 40/64/82/96 units, 4/6/7/8 discs.
Mushroom_Walk_max.unity: obstacle set 1/dualmush with its actual Mushroom prefab children and MushroomKnockback components. Adapted paired/staggered mushroom lanes on plain sections.

IMPORTANT — EDIT BEFORE FULL PLAYTEST
Both hollow sections have 5 full rings of 40 patches (200 per section), intentionally uncarved. Delete or disable patches to create a continuous safe corridor, or temporarily disable the entire group to test transfers. Individual patch visual meshes are baked by material, so deleting patches removes their own visuals, colliders and hazard script. Do not combine whole rings while still editing.
Keep the entry and exit safety chambers clear. The exit alignment begins at local z=15; exit at z=17.75.
Suction uses exact original aperture center and controlled transfer, not a physical force. The old opening is smaller than V1; verify character clearance and camera.

PLAYTEST
Start Game, select Forest Tutorial Manager V2, set Preview Section to 2 or 4, use component context menu Preview selected trunk (Play Mode). Preview final bloom (Play Mode) tests connections and crown. Restart Play Mode between previews.
Confirm mushroom knockback and gaps are jumpable, carve both thorn sections, test automatic exit alignment, healing, respawn and reconstruction.
The scripts were statically checked against the archive but cannot be compiled or tested in Unity here.
