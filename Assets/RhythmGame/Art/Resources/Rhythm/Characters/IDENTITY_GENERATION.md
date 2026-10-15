# 캐릭터 외형 보정 및 표정

2026-10-14 외형 보정. 사용자 제공 `1791858522075.png`를 외형 기준으로, `kk4 (1).mp4`를 동작 참고로 사용했습니다. 사진에서 가려진 팔·몸·발은 복원 생성한 부분이며 원본 픽셀과 동일한 모델이 아닙니다.

최종 런타임 아트는 `IdentityBodies.png`와 `IdentityBlink.png`입니다. 내장 image_gen 편집 도구, transparent_background=true, 각각 2172×724 RGBA. 이전 `FrontBodies.png`와 그 프롬프트 기록은 보관만 하며 게임에서는 로드하지 않습니다.

안경·눈매·속눈썹·입술·머리 형태를 아트에 보존했습니다. 깜빡임은 별도 프레임의 눈 부분만 캐릭터별로 정렬해 합성합니다. 몸·실루엣·알파는 항상 기본 아트입니다. 초록/노랑의 안경 테두리는 기본 아트에서 유지하며 아이보리의 불투명 선글라스에는 눈 합성을 하지 않습니다. 입은 원래 입 모양의 주변 UV만 소폭 변형합니다.

## 기본 아트 프롬프트

편집 대상: 사용자 제공 `C:/Users/User/Desktop/1791858522075.png`.

```text
Use case: identity-preserve. Edit the attached character reference image into a production sprite lineup while preserving EXACTLY these FIVE character identities, faces, accessories, original body proportions, soft clay material and colors. This is an identity correction, NOT a redesign. The attached photo is the ONLY appearance reference. Separate the five figures, complete only the parts occluded by other figures, arrange in one horizontal row on REAL transparent alpha, left to right GREEN, BLUE, IVORY, PINK, YELLOW. Every figure faces the viewer, feet same baseline, arms relaxed slightly away from sides (not crossed), with two short legs. No character overlaps. Preserve:
GREEN: slender tall pear/teardrop figure, smoothly elongated stalk crown, muted apple green; exactly ONE large vertical oval eye, its original BLACK eyeglass rim and thin diagonal black strap across the face; original small O mouth and arched eyebrow. No generic cyclops without eyewear.
BLUE: tall saturated sky-blue figure with THREE thick smooth crown lobes joined directly to head, like a rounded three-finger hand, NOT balls on stalks. Preserve its recognizable inward-slanted stern half-lidded eyes and eyebrows, white sclera and dark pupils, tiny downturned mouth. Its body is fairly tall and narrow.
IVORY: largest/tallest character, massive continuous cream droplet silhouette, hooked tip bending to VIEWER RIGHT, soft clay skin, broad body/face integrated without a narrow neck or separate round head. Preserve glossy BLACK CAT-EYE SUNGLASSES with bridge, two thin arched eyebrows, thick protruding PINK LIPS slightly parted, and small cream droplet hanging from lower lip. NEVER replace sunglasses with visible white eyes. Large rounded arms and short feet. Ivory about 1.7 times height of the others.
PINK: original soft pink figure with two thick elongated bulb-tipped antennae, large outlined oval eyes with original long upper EYELASHES, curved brows, round pink BLUSH patches, small pursed mouth, and original fairly narrow tall torso. Preserve feminine facial details exactly.
YELLOW: original golden yellow figure with ASYMMETRIC appendages: viewer-left is a hollow trumpet/cup opening on a stalk, viewer-right is a rounded bulb. BLACK asymmetrical round eyeglasses and angled brow must stay. Original small off-center O/vertical mouth. NOT two symmetric balls, not eyelashes.
Keep photo's soft tactile clay surface and broad diffuse studio highlights; no neon colors, no candy gloss. Do not make bobbleheads, round spherical heads on tiny bellies, babies, Funko toys, or generic smiling mascots. Facial expressions remain the same recognizable restrained/skeptical attitudes as the reference, not broad toothy smiles. Preserve all defining facial features IN the artwork, do not leave blank faces. Layout: wide horizontal 3:1 canvas, five generous nonoverlapping equal-width columns, centers at10%,30%,50%,70%,90%, all feet around92%height. Ivory tall, others around60%canvasheight. No names, no text, no ground shadow, no floor, no rings, no props, no watermark, no checkerboard background. Transparent isolated full-body figures.
```

## 눈 감기 프롬프트

편집 대상: 위에서 생성한 IdentityBodies.png. 전신 프레임은 교체하지 않고 정렬한 눈 영역만 사용합니다.

```text
Edit this EXACT transparent character lineup into its eye-blink animation frame. Change ONLY the open eyeballs/eyelids of green, blue, pink and yellow to naturally closed eyelids. Lock every character's exact pixel position, scale, silhouette, pose, color, material, lighting, mouth, accessories and canvas dimensions. Preserve GREEN's black eyeglass rim and diagonal strap while closing the eyelid INSIDE the lens (do not remove the eyeglass). Preserve BLUE's stern eyebrows and angled eyelid shape while closing its eyes. Preserve PINK's lashes and cheek blush, use curved shut eyelids with lashes. Preserve YELLOW's black round glasses and asymmetric crown; close eyelids INSIDE the glasses. IVORY remains COMPLETELY IDENTICAL, since opaque black sunglasses hide its eyes; do not add visible eyes or change lips/drop. No smile changes, no body changes, no moving the figures, no cropping, no extra figures, no outlines added. This must align pixel-for-pixel with the supplied source for eye-only compositing. Real transparent background, no checkerboard. Return same full lineup, same2172x724 wide aspect.
```
