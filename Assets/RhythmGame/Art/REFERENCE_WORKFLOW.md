# 첨부 플레이 화면 에셋

## 승인된 무대 커튼 타이틀 — 2026-10-15

사용자가 선택해 다시 첨부한 `codex-clipboard-cb99d14d-b2da-4f87-bfd7-4570be202cf7.png`를 `Resources/Rhythm/Menu/StageTitle.png`에 수정 없이 복사했습니다. 1672×941 PNG이며 SHA256은 `6B0EB31A321D5BC02FF97315F7CF174922112225BA768C028DB6FA844B4347B7`입니다. NPOT 크기 변환·밉맵·텍스처 압축 없이 가져옵니다. 기존 후보와 첨부 원본은 보존합니다.

이미지 안의 로고·캐릭터·커튼·안내 문구는 그대로 유지합니다. `TitleStage.shader`가 로고의 밝은 크림색 부분에만 약 7.5초 주기의 광택을 더하고, 하단의 흰 안내 글자를 약 3초 주기로 밝기 변화시킵니다. `TitleStageEffectsGraphic`이 별도 투명 UI 메시로 조명·42개 금빛 입자·입력 위치의 원형 파동을 그립니다. 래스터 이미지를 다시 생성하거나 캐릭터 외형을 교체하지 않았습니다. 화면 전체 입력은 실제 컨트롤러의 노래 선택 전환에 연결합니다.

- `Resources/Rhythm/GameplayReference.png`: 사용자 첨부 원본의 수정 없는 복사본. SHA256 `3DA97CFD888B412F499C0985ACB41206B22A592C6F2CAE4646619CE80765C951`.
- `Resources/Rhythm/GameplayClean.png`: 내장 `image_gen` 편집 도구로 공연장 배경을 검정으로 바꾸고 예시 노트·판정·점수 숫자를 제거한 정리 레이어.

원본 PNG는 다시 저장하거나 리사이즈하지 않았습니다. Unity TextureImporter는 NPOT 변환 없음, 압축 없음, 밉맵 없음으로 설정합니다. 화면 비율은 1672:941을 유지합니다.

실제 화면 하단의 발밑 고리는 원본 이미지에서 표시하고, 캐릭터는 아래 정면 아트와 표정 방식을 사용합니다. 각 색의 노트와 PERFECT 글자는 원본에서 UV 영역을 지정해 직접 그립니다. 일시정지는 공통 메뉴 버튼 스타일이며, 동적 점수·콤보는 원래 위치에 텍스트로 표시합니다. 하단 판정선과 숫자가 지워진 점수 카드에는 정리 레이어를 사용합니다. 이것은 한 장의 예시 이미지에서 플레이 요소를 분리한 구현이며 모든 렌더링 픽셀이 원본과 동일하다는 의미는 아닙니다.

## 원본 아트 기반 캐릭터 애니메이션

2026-10-14 외형 보정 이후 플레이 캐릭터는 `Characters/IdentityBodies.png`를 사용합니다. 사용자가 제공한 `1791858522075.png`를 기준으로 안경·눈매·속눈썹·입술·머리 형태를 복원했으며 가려진 몸 부분은 생성한 부분입니다. 원본 `GameplayReference.png`와 `Menu/Characters.png`는 보존합니다. `CharacterArtworkGraphic`은 32×40 격자에서 체형별 어깨·골반을 변형합니다. `CharacterFace.shader`는 공통 눈·입을 그리지 않고 기본 얼굴을 유지하며, `IdentityBlink.png`의 눈 영역만 정렬 합성하고 입 주변을 소폭 변형합니다. 아이보리의 선글라스는 고정합니다. 음악 시계 기반이므로 일시정지 시 관절과 표정이 함께 고정됩니다. 최종 프롬프트는 `Resources/Rhythm/Characters/IDENTITY_GENERATION.md`에 있습니다. 이전 `FrontBodies.png`는 사용하지 않습니다.

`ReferenceArtwork.shader`의 모드 6은 링과 작은 빛 효과를 바닥에 고정합니다. 원본 링 영역에 포함된 캐릭터 픽셀은 고정 레이어에서 제외해, 캐릭터가 떠오를 때 같은 발이 두 번 보이지 않게 합니다. `GameplayCharacterView`가 레인별 몸 레이어와 개별 표정 머티리얼을 관리합니다. 정면 아트의 폭은 비율에 맞춰 계산하며 원래 레인 중심과 발밑 위치·높이를 유지합니다.

메뉴에서는 원본 투명 PNG를 다섯 UV 영역으로 나눕니다. 임포트 해상도가 원본보다 작아도 정규화 좌표로 같은 영역을 사용하며, 기존 전체 이미지의 위치·비율을 유지합니다. 동작 시안과 달리 현재 게임의 메뉴 정면 아트를 새로 만들지는 않았으며, 실제 적용된 기존 앉은 뒷모습을 애니메이션합니다.

## 반투명 레인과 세로 네온 제거

`ReferenceArtwork.shader`의 Lane floor 모드는 측정된 5개 레인 영역을 은은한 녹색·파랑·크림·보라·주황으로 채우고, `_LaneOpacity`를 0.65로 적용해 레인 투명도를 35%로 설정합니다. 원본에 포함된 세로 네온 선을 사용하지 않고 하단 가로 판정선만 합성합니다. Characters 모드는 `ReferenceCharacterMask.cginc`의 캐릭터 윤곽과 발밑 고리·빛 효과를 표시합니다. PERFECT 영역도 가장자리의 네온 선이 다시 나타나지 않도록 잘라 표시합니다. PNG 원본은 수정하거나 재생성하지 않습니다. 배경 영상은 반투명 바닥을 통해 비쳐 보이고, 영상이 없으면 검정 배경 위에 레인 색상이 표시됩니다. 이 바닥 렌더링은 입력 좌표와 별개입니다. 현재 입력은 캐릭터가 있는 하단 C 영역(Y=740~941)으로 제한하며, 판정선 타이밍은 Y=654를 유지합니다.

## 사용한 최종 편집 프롬프트

도구: 내장 `image_gen` (CLI/API fallback 사용 안 함).

```text
Edit this exact supplied landscape rhythm game screenshot into a CLEAN STATIC PLAYFIELD asset, keeping the original composition, camera, 5-lane perspective geometry, neon line positions, materials and colors precisely unchanged. Do NOT redesign or reimagine. Changes allowed ONLY: replace the entire concert/crowd/stage background outside the highway with pure solid #000000 black; remove ALL floating playable note rectangles and long-note tails above the judgement line; remove the PERFECT word, spark particles and hit flash near the judgement line; erase ONLY the score digits '987,630' and combo digits '128' in the upper-right card, leaving that exact card and cyan COMBO caption intact. Inpaint these erased dynamic elements with the same dark lane surface/material underneath. Preserve the exact five foreground characters with every identity/detail/pose/size/position unchanged (green at x312, blue x585, large cream x835, pink x1090, orange x1354), their glows and rings, the bottom highway panel textures, the cyan horizontal hit line at y654 of the 1672x941 image, all vertical lane border glows and the exact pause icon upper left. Lane colors left to right GREEN, BLUE/CYAN, PEACH/CREAM center, MAGENTA, ORANGE. Keep every permanent element at its original coordinate. The lanes are empty and ready for real game notes to be drawn dynamically. Original 1672:941 aspect ratio, edge-to-edge, no crop, no extra labels, no added details. Main requirement exact original design with ONLY background black and baked sample gameplay elements erased.
```
