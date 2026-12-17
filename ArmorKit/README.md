# SketchLand armor

Save a copy before drawing. Both documents use the player's original pixel density. Leave Visuals at 1.1.

1. In Armor_Template.kra, sketch on Idle concept. Toggle Iron fit for a fit check. The left pose uses the first idle frame and rigid limb transforms. The right view uses the original 256 × 512 source layout. Both are guides. Paint layers are independent and changes do not sync across poses or files.
2. In Iron_Frames.kra, choose a paint layer inside Gold or Diamond. Draw inside the gold borders over the iron reference. Left and right are the character's bone names. Preserve the existing orientation and padding if reusing iron settings. For larger designs, use larger frames and refit in Unity.
3. Hide Original iron, Crop outlines, Backdrop and the unused tier. Check for checkerboard transparency. Export the entire 768 × 512 canvas as an 8-bit RGBA PNG with alpha, without resizing or trimming.
4. Double-click Split.command on macOS and choose that PNG. It creates a new folder beside it with six centered frames. The system image converter may round partially transparent colors.
5. Import the six PNGs into Unity as individual sprites at 256 PPU with centered pivots. Copy the iron wearable settings to the corresponding new items and replace each sprite in the wearable preview. The helmet uses Head, chest uses Spine, shoulders use upper arms and boots use shins. Keep iron's piece-specific scales, offsets and rotations as a starting point. Preview idle, walking and swings before saving.

For manual crops, coordinates start at the top left.

| Piece | X | Y | Width | Height |
|---|---:|---:|---:|---:|
| Helmet | 53 | 53 | 150 | 150 |
| Chestplate | 347 | 73 | 73 | 110 |
| Right shoulder | 606 | 88 | 68 | 80 |
| Left shoulder | 90 | 344 | 76 | 80 |
| Right boot | 344 | 340 | 80 | 88 |
| Left boot | 604 | 340 | 71 | 87 |
