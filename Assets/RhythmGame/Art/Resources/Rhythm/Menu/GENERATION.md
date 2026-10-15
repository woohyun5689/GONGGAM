# Video-first menu assets

These assets are consumed by `VideoFirstMenuView`; none replaces gameplay artwork.

- `Characters.png`: transparent, rear-facing five-character foreground. Generated with the built-in imagegen tool from the approved `output/imagegen/video-first-scenes-20261014/01-title.png` concept. A second imagegen pass removed alpha residue. The generated PNG was copied unchanged into this project; its transparency is retained.
- `Marino.jpg`, `Tak.jpg`: stills at 20 seconds of the existing local WebM videos, extracted with FFmpeg at 480 px width. Referenced by the songs' `menuThumbnail` fields. No new background video or online streaming service was added.
- `../Fonts/NanumGothic-Regular.ttf`: unmodified Nanum Gothic from https://github.com/google/fonts/tree/main/ofl/nanumgothic, distributed with its `OFL.txt` license.

## Initial imagegen prompt

Edit the provided approved game title concept. Produce ONLY the five rear-facing seated mascots along its bottom, as one horizontal foreground asset with true transparent background. Preserve their exact shapes, materials, colors, proportions and left-to-right order: green one crest with black glasses strap, blue three rounded antenna fingers, large ivory curled head center, pink two antennae, yellow two antennae. Same baseline; center ivory 1.5 times the others' height. They face away from viewer watching a video. Remove absolutely ALL video/photo background, sofa, title, buttons, UI, shadows on environment, text. No neon, rings, outlines, glow. Keep subtle natural shading on bodies only. Full bodies and feet, no cropped anatomy. Wide 3:1 composition; group occupies 90% width and 90% height, with generous transparent gaps between silhouettes. This transparent PNG is a production foreground overlay for a Unity game menu; alpha outside characters must be zero.

## Alpha cleanup prompt

Precision alpha cleanup of the provided five-mascot transparent game foreground. Preserve all five characters, their proportions, exact colors, seating, order, shapes and baseline. Remove every isolated speck, white residue, colored fringe, floating pixel and halo in the gaps and around their silhouettes. Only the connected five solid characters should remain. Background and gaps must have real alpha=0 with clean smoothly antialiased silhouette edges. No new shadows, text, furniture, extra objects, lights or glow. Keep the 3:1 wide framing with all feet visible.
