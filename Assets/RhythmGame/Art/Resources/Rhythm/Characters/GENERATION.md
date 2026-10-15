# 정면 캐릭터 아트와 표정

> 이전 시안 기록입니다. 아래 FrontBodies.png와 공통 얼굴 셰이더는 외형 차이로 교체되었습니다. 현재 게임은 IdentityBodies.png/IdentityBlink.png를 사용하며 최종 생성 프롬프트는 [IDENTITY_GENERATION.md](IDENTITY_GENERATION.md)에 있습니다.

2026-10-14 사용자가 제공한 [KEKEFIVE Baby Groove Dance](https://www.youtube.com/watch?v=JMSy0U8g70s)의 팔·발 움직임과 표정 변화를 참고했습니다. 영상에서 이미지를 추출해 사용하지 않았습니다.

`FrontBodies.png`는 내장 `image_gen` 도구로 만든 2172×724 RGBA 정면 캐릭터 아틀라스입니다. 참조 입력은 기존 `GameplayReference.png`이며 원본은 보존했습니다. 왼쪽부터 초록·파랑·아이보리·분홍·노랑이고, 아이보리의 큰 체격과 각 머리 장식을 유지했습니다. 얼굴이 없는 몸 그림 위에 `CharacterFace.shader`가 눈·동공·눈꺼풀·입을 그립니다. 따라서 대기 중 눈 깜빡임, 성공 시 웃음, 미스 시 찡그림이 관절과 같은 음악 시계에 맞춰 바뀝니다. 메뉴의 앉은 뒷모습 아트는 별도입니다.

`GameplayCharacterView.FrontBounds`는 원본 해상도의 캐릭터별 좌표이며 임포트 해상도에 맞게 정규화합니다. 원래 레인 중심·발밑 위치·높이를 유지하고 아트 비율에 맞춰 폭을 계산합니다. 원본 PNG의 알파를 유지했으며 렌더링 시 아주 낮은 알파의 생성 잔여 픽셀만 제거합니다.

## 최종 생성 프롬프트

도구: 내장 `image_gen` / transparent_background=true / 참조: GameplayReference.png.

```text
Use case: identity-preserve. Asset type: production transparent game sprite atlas for five rhythm-game characters. The attached gameplay screenshot is the identity reference ONLY: preserve the five little glossy clay toy mascots along the bottom, their colors and distinctive head silhouettes. Create a NEW front-facing neutral-pose atlas of those same five mascots, in one horizontal row, on REAL transparent alpha with no background, shadows, rings, scenery, typography or UI. Left to right: bright lime green with a single teardrop/short knob on crown; sky blue with three rounded bulb antennae; taller ivory cream with a long curved flame/drop curl on crown; hot pink with two ball-tipped antennae; warm golden yellow/orange with two ball-tipped antennae. Keep precisely those five identities from the reference, not other creatures. Each has a large round head, a small rounded torso, two short rounded separate arms, and two stubby separated legs/feet. Facing straight at viewer, orthographic front view, symmetrical relaxed A pose, arms extending diagonally downward and outward with visible transparent gaps between hands and torso. Feet shoulder width with a narrow transparent gap. Arms must be attached to shoulders; legs attached to hips. Smooth glossy softly lit 3D clay/plastic material matching reference. CRITICAL: leave the entire front of each head smoothly BLANK, without any eyes, eyebrows, nose or mouth; the game draws and animates facial features over these blank face surfaces. No other decoration. Layout in five evenly spaced equal-width columns, centers at 10%,30%,50%,70%,90% of canvas width. Feet all on same baseline at 92% image height, characters never touch. Ivory is about 1.5x taller than other characters; others equal height. Wide landscape canvas, approximately 3:1 aspect, generous transparent gutters. No baked checkerboard. No labels.
```
