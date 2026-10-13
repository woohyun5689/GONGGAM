# 첨부 플레이 화면 에셋

- `Resources/Rhythm/GameplayReference.png`: 사용자 첨부 원본의 수정 없는 복사본. SHA256 `3DA97CFD888B412F499C0985ACB41206B22A592C6F2CAE4646619CE80765C951`.
- `Resources/Rhythm/GameplayClean.png`: 내장 `image_gen` 편집 도구로 공연장 배경을 검정으로 바꾸고 예시 노트·판정·점수 숫자를 제거한 정리 레이어.

원본 PNG는 다시 저장하거나 리사이즈하지 않았습니다. Unity TextureImporter는 NPOT 변환 없음, 압축 없음, 밉맵 없음으로 설정합니다. 화면 비율은 1672:941을 유지합니다.

실제 화면 하단의 캐릭터와 발밑 고리는 원본 이미지에서 표시합니다. 일시정지 아이콘과 각 색의 노트, PERFECT 글자도 원본에서 UV 영역을 지정해 직접 그립니다. 동적 점수·콤보는 원래 위치에 텍스트로 표시합니다. 하단 판정선과 숫자가 지워진 점수 카드에는 정리 레이어를 사용합니다. 이것은 한 장의 예시 이미지에서 플레이 요소를 분리한 구현이며 모든 렌더링 픽셀이 원본과 동일하다는 의미는 아닙니다.

## 반투명 레인과 세로 네온 제거

`ReferenceArtwork.shader`의 Lane floor 모드는 측정된 5개 레인 영역을 은은한 녹색·파랑·크림·보라·주황으로 채우고, `_LaneOpacity`를 0.15로 적용해 배경 영상의 명암을 대부분 유지합니다. 원본에 포함된 세로 네온 선을 사용하지 않고 하단 가로 판정선만 합성합니다. Characters 모드는 `ReferenceCharacterMask.cginc`의 캐릭터 윤곽과 발밑 고리·빛 효과를 표시합니다. PERFECT 영역도 가장자리의 네온 선이 다시 나타나지 않도록 잘라 표시합니다. PNG 원본은 수정하거나 재생성하지 않습니다. 배경 영상은 반투명 바닥을 통해 비쳐 보이고, 영상이 없으면 검정 배경 위에 레인 색상이 표시됩니다. 시각 표현만 변경하므로 레인의 어느 높이를 눌러도 기존과 같이 입력됩니다.

## 사용한 최종 편집 프롬프트

도구: 내장 `image_gen` (CLI/API fallback 사용 안 함).

```text
Edit this exact supplied landscape rhythm game screenshot into a CLEAN STATIC PLAYFIELD asset, keeping the original composition, camera, 5-lane perspective geometry, neon line positions, materials and colors precisely unchanged. Do NOT redesign or reimagine. Changes allowed ONLY: replace the entire concert/crowd/stage background outside the highway with pure solid #000000 black; remove ALL floating playable note rectangles and long-note tails above the judgement line; remove the PERFECT word, spark particles and hit flash near the judgement line; erase ONLY the score digits '987,630' and combo digits '128' in the upper-right card, leaving that exact card and cyan COMBO caption intact. Inpaint these erased dynamic elements with the same dark lane surface/material underneath. Preserve the exact five foreground characters with every identity/detail/pose/size/position unchanged (green at x312, blue x585, large cream x835, pink x1090, orange x1354), their glows and rings, the bottom highway panel textures, the cyan horizontal hit line at y654 of the 1672x941 image, all vertical lane border glows and the exact pause icon upper left. Lane colors left to right GREEN, BLUE/CYAN, PEACH/CREAM center, MAGENTA, ORANGE. Keep every permanent element at its original coordinate. The lanes are empty and ready for real game notes to be drawn dynamically. Original 1672:941 aspect ratio, edge-to-edge, no crop, no extra labels, no added details. Main requirement exact original design with ONLY background black and baked sample gameplay elements erased.
```
