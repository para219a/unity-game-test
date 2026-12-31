# unity-game-test — Kiki Rabbit Runner v1.1.0

Unity 6 URP (6000.0.32f1) 세로형 파스텔 캐주얼 런게임입니다.
하늘·무지개·구름·열기구·벚꽃 나무·풍차·분홍 지붕 성이 보이는 파스텔 분홍 도로 위에서
**Plumberry Plains Vol. 2의 Kiki The Rabbit**(민트 가방 + 분홍 리본)가 달립니다.

- 패키지: `com.jinisoft.neonrunner` · 제품명 `Kiki Runner` · 버전 **1.1.0 (versionCode 2)**
- 세로 고정(Portrait), 60fps 목표
- 씬·UI·머티리얼·텍스처·프리팹·Animator 컨트롤러는 전부 `Assets/Editor/NeonRunnerBuilder.cs`가 빌드 시 코드로 생성

## 조작

- 좌우 스와이프/드래그(화면 폭으로 정규화) 또는 ←/→ 키: 3차선 이동, 이동 중 몸 기울기
- 코인 먹기: 반짝임 + 효과음 + 짧은 진동
- 장애물(나무 상자·파랑 콘·분홍 줄무늬 바리케이드) 충돌: 하트 1개 소모, 진동 + 화면 흔들림 + 충돌음
- 하트 3개를 모두 잃으면 게임 오버, 상단 오른쪽 일시정지(Time.timeScale = 0)

## 3D 카메라 연출 (dev-main seq 617)

- **시작 화면**: 카메라가 Kiki 앞쪽 3/4 각도에서 얼굴을 비추며 천천히 좌우로 흔들림
- **게임 시작**: `orbitT 0→1`(1.7초 SmoothStep)로 Kiki 주위를 약 180° 돌아 뒤쪽 추격 카메라로 이동
- **달리는 중**: 걸음/핸드헬드 흔들림(속도 연동), 속도에 따라 FOV 50°→62° 확대, 차선 추적은 지연(`followLag`) + 스무스
- **좌우 이동**: 이동 방향 반대로 카메라 롤(±6.5°, `LaneVelocityNormalized`)
- **충돌**: 위치 + 회전 셰이크 임펄스 (`TriggerShake`)
- **게임 오버**: `orbitT 1→0`으로 다시 Kiki 앞쪽으로 회전해 `@pain` 얼굴을 보여줌 (게임오버 패널은 아래쪽 정보만, 중앙 투명)

## 3D 월드 깊이 효과 (dev-main seq 618)

- **곡선 도로·오르막/내리막**: `TrackCurve`가 `OffsetX(d)`(좌우 곡선)+`OffsetY(d)`(경사)를 정의하고, 도로/연석/잔디 메시(`CurvedGridMesh`)·가로수/울타리/꽃/풍차/성(`CurveFollower`)·장애물·코인·플레이어·카메라가 모두 같은 위상(`GameManager.Travelled`)으로 휘어짐
- **근경 속도감**: 도로 연석 줄무늬, 4.2 m 간격 울타리 세그먼트, 벚꽃나무·꽃·근접 덤불이 도로 옆을 빠르게 지나감
- **원경 느린 원근**: 구름(CloudDrift로 천천히 좌우 이동·상하 흔들림), 열기구(BalloonBobber), 먼 성·언덕
- **파티클**: 코인 획득 반짝임(`CoinSparkleFX`), 달릴 때 발밑 먼지(`FootDustFX`, 속도 연동 방출)
- **실시간 그림자**: Directional Light `LightShadows.Soft` + URP `shadowDistance 62`·2 cascades·2048 shadow map, Kiki/장애물/나무/울타리가 도로·잔디에 그림자
- **원근감**: 원근 카메라 + 속도 연동 FOV, 장애물이 가까워질수록 크게 보임

## 빌드 & 릴리스

- GitHub Actions(`.github/workflows/build.yml`)가 `main` 푸시(경로 필터)와 `v*` 태그 푸시에서 Android APK를 빌드합니다.
- **버전 단일화**: `v1.1.0` 태그 → `APP_VERSION=1.1.0`, `VERSION_CODE` 파일 → `APP_VERSION_CODE=2`를
  game-ci `version` / `androidVersionCode` 입력으로 넘기고(`-buildVersion`/`-androidVersionCode` CLI 인자), `NeonRunnerBuilder`가 이를 읽어 `PlayerSettings.bundleVersion` / `bundleVersionCode`에 기록
- **서명**: 전용 release 키스토어(`neonrunner`, RSA 2048, SHA-256 `F6:34:56:66:…:8F:E2:5C`)를
  GitHub Actions 시크릿 `ANDROID_KEYSTORE_BASE64` / `ANDROID_KEYSTORE_PASSWORD` / `ANDROID_KEY_PASSWORD`로만 보관하고
  game-ci `androidKeystoreName`/`androidKeystoreBase64`/`androidKeystorePass`/`androidKeyaliasName`/`androidKeyaliasPass` 입력으로 전달(저장소에 커밋하지 않음). 태그 푸시면 `kiki-runner-apk` 아티팩트와 GitHub Release에 APK를 자동 업로드합니다.
- Unity 라이선스(`UNITY_LICENSE` .ulf) 만료일: **2027-01-08** — 만료 전 재활성화 필요.

## Kiki The Rabbit 라이선스

- 출처: [Plumberry Plains Vol. 2 — ChibiPup](https://chibipup.itch.io/plumberry-plains-vol-2-even-more-free-animal-friends-for-your-village)
- 상업용·수정·빌드 임베드 허용 / **원본 파일 재배포 금지**
- 이 저장소는 공개이므로 원본 FBX를 커밋하지 않고, CI 빌드 단계에서 `Tools/fetch_kiki.py`가 itch.io 공식 무료 다운로드로
  받아 `Assets/Models/Kiki/`에 넣은 뒤 빌드합니다(APK에만 컴파일 임베드). 자세한 내용은 `Assets/Models/Kiki/ATTRIBUTION.md`.

## 스크립트 구성 (`Assets/Scripts/`)

| 파일 | 역할 |
| --- | --- |
| `GameManager.cs` | 상태(Ready/Playing/Paused/GameOver), 점수·코인·하트, 최고 점수, 더티체크 HUD, 60fps·세로 고정 강제 |
| `PlayerController.cs` | 3차선 스와이프/드래그(화면 폭 정규화), 기울기·바운스, 하트/무적, Kiki Animator, 충돌 처리 |
| `ObstacleSpawner.cs` | 거리 기반 스폰, 장애물·코인 오브젝트 풀(스폰 중 Instantiate/Destroy 없음) |
| `ObstacleMover.cs` | FixedUpdate 이동 + z-구간 스윕 충돌 판정 |
| `CoinPickup.cs` | 풀링 코인 회전·스윕 수집 판정 |
| `CameraController.cs` | 카메라 연출(앞↔뒤 궤도, 속도 FOV, 흔들림, 반대 롤, 충돌 셰이크) |
| `TrackCurve.cs` | 곡선 도로·언덕의 공용 오프셋 함수(좌우 X + 상하 Y) |
| `CurvedGridMesh.cs` | 도로·연석·잔디 스트립 메시를 매 프레임 `TrackCurve`로 굽힘 |
| `CurveFollower.cs` | 나무·울타리·꽃·덤불·풍차·성을 `TrackCurve` 위치로 이동 |
| `CloudDrift.cs` | 원경 구름의 느린 표류·흔들림 |
| `RoadScroller.cs` | 도로·연석 UV 스크롤(`Mathf.Repeat(offset, 1f)`) |
| `SoundFx.cs` | 런타임 합성 AudioClip(코인·버튼·충돌·하트) + AudioSource 재생 |
| `VibrationHelper.cs` | Android Vibrator 짧은 진동(코인·버튼) + `Handheld.Vibrate()`(충돌) |
| `WindmillSpinner.cs` / `BalloonBobber.cs` | 풍차 날개 회전, 열기구 부유 |

## 에디터 구성

- `Assets/Editor/NeonRunnerBuilder.cs` — 전체 씬/UI/프리팹/머티리얼 생성 + Android APK 빌드 + (가능하면) 에디터 스크린샷 캡처
- `Assets/Editor/PastelArt.cs` — 도로·연석·상자·바리케이드·코인·하트·버튼 등 파스텔 텍스처/스프라이트 절차 생성
- `Assets/Fonts/Jua-Regular.ttf` — SIL OFL 한글 폰트(주아), 라이선스 `Jua-Regular-OFL.txt`
- `Assets/TextMesh Pro/` 삭제 — TMP를 쓰지 않고 legacy `UnityEngine.UI.Text` + 주아 폰트로 렌더(중복 TMP Essential Resources 제거)

## 이전 검토 의견(#569 1~9번) 반영 요약

1. 버전 단일화 — `NEON...` 하드코딩 제거, `APP_VERSION`/`APP_VERSION_CODE` 환경변수 사용 (`NeonRunnerBuilder.cs` `PrepareAndroidSettings`)
2. 고정 release 키스토어 — `PlayerSettings.Android.useCustomKeystore` + GitHub 시크릿의 전용 JKS
3. 충돌 터널링/60fps — `ObstacleMover`/`CoinPickup` FixedUpdate + 스윕 z-구간, `GameManager.Awake`에서 `Application.targetFrameRate = 60`, `QualitySettings.vSyncCount = 0`
4. 라이선스 만료 2027-01-08 보고
5. `.meta` 커밋(스크립트·폰트·에디터·문서), 중복 `Assets/TextMesh Pro/` 제거
6. HUD 더티체크(`GameManager.RefreshHud`), 오브젝트 풀(`ObstacleSpawner`), 거리 기반 스폰으로 밀도 증가 완화
7. 드래그 `Screen.width` 정규화(`PlayerController.AccumulateDrag`), UV 오프셋 `Mathf.Repeat` (`RoadScroller`)
8. `EditorApplication.Exit`은 `Application.isBatchMode`일 때만 (`ExitOnlyInBatchMode`)
9. `build.yml` — `permissions: contents: write`, 태그 시 Release 업로드, `main` paths 필터, concurrency 취소, 최신 메이저 액션, `Assets/**`·`ProjectSettings/**` 캐시 키

## 초기 실행 위아래 거꾸로 버그 원인

`ProjectSettings/ProjectSettings.asset`의 `defaultScreenOrientation: 1`은 `UnityEditor.UIOrientation` 직렬화 값으로
**1 = PortraitUpsideDown**(0 = Portrait)이었습니다. 0으로 고치고 `NeonRunnerBuilder`에서
`PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait` + `allowedAutorotate*` 강제,
런타임 `GameManager.Awake`에서 `Screen.orientation = ScreenOrientation.Portrait` / `autorotateToPortraitUpsideDown=false`를 적용했습니다.
