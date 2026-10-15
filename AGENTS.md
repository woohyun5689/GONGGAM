# APK 버전 관리

- 사용자 요청: 앞으로 APK는 `0.0.1` 형식으로 버전을 관리하고 제목에 버전을 표시한다.
- 버전의 기준은 `ProjectSettings/ProjectSettings.asset`의 `bundleVersion`과 `AndroidBundleVersionCode`다. 빌드 전에 현재 값과 기존 APK 빌드 보고서를 확인한다.
- 새 버전의 APK 빌드를 요청받으면 별도 버전 지정이 없는 한 마지막 성공 버전의 패치를 1 올린다. 예: `0.0.1` → `0.0.2`. 실패한 빌드의 재시도에서는 버전을 올리지 않는다.
- Android Bundle Version Code도 마지막 성공 빌드보다 큰 정수로 올린다. 패키지 ID와 기존 테스트 서명은 유지한다.
- APK 이름은 `Gonggam-{version}.apk`, 앱 표시 이름은 `Gonggam {version}`으로 맞추고 이전 버전 파일을 보존한다. 버전별 출력은 프로젝트 상위 `output` 폴더에 둔다.
- `AndroidApkBuild.Build`로 빌드한 뒤 APK의 실제 버전, 앱 이름, 서명을 확인한다.
