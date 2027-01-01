# unity-game-test — Kiki Rabbit Runner v1.1.3

Unity 6 URP (6000.0.32f1) 세로형 파스텔 캐주얼 런게임입니다.
하늘·무지개·구름·열기구·벚꽃 나무·풍차·분홍 지붕 성이 보이는 파스텔 분홍 도로 위에서
**Plumberry Plains Vol. 2의 10마리 캐릭터**(기본 Kiki The Rabbit) 중 고른 친구가 달립니다.

- 패키지: `com.jinisoft.neonrunner` · 제품명 `Kiki Runner` · 버전 **1.1.3 (versionCode 5)**
- 세로 고정(Portrait), 60fps 목표, `Screen.safeArea` 기반 컷아웃 안전 영역 UI
- 씬·UI·머티리얼·텍스처·프리팹·Animator 컨트롤러는 전부 `Assets/Editor/NeonRunnerBuilder.cs`가 빌드 시 코드로 생성

## v1.1.3 변경 요약 (10종 캐릭터 첫 시작 선택 + 결함 4건 + 실기 제보 2건)

1. **10종 캐릭터 첫 시작 선택** — `plumberry-plains-vol-2` 10마리(키키·브루노·어니·프레야·호머·올리·오슨·핍·포피·지니아)를 `Tools/fetch_kiki.py`가 CI 빌드 때 `Assets/Models/Characters/<id>/`로 받아옵니다(모델+@run/@idle/@pain+공식 `portrait.png`). `CharacterCatalog.cs` + `SettingsStore.SelectedCharacter/HasChosenCharacter(KIKI_CHARACTER)`, 첫 실행 시 캐릭터 보드 자동 노출, 타이틀 `캐릭터` 버튼·설정 `캐릭터 변경 · 지금: …` 버튼으로 재진입(재진입 시 X로 닫기), 하단 `이 친구로 시작하기`.
2. **`04_leaderboard` SafeArea 겹침 수정** — `BoardList`를 상단 포디움↔하단 그룹 사이 stretch(`offsetMax.y -965 / offsetMin.y +434`, 뷰포트 = SafeArea − 1399 → 1656px에서 257px)로 바꾸고 `BoardPinnedRow`를 하단 고정(434)으로 옮겼습니다. 자동 스크롤은 실측 뷰포트 높이(`boardListViewport.rect.height`)로 계산해 1656px에서도 12위 강조줄·안내 문구·버튼이 0px 겹침으로 보입니다(안전 높이 < 1559px 극단 인셋은 160px 클램프+경고 1회).
3. **`06_help` 카드 1/4 토끼 얼굴 Y축 반전 수정** — `PastelArt.CreateHelpIllustration1()`의 눈·광택·볼·코·입·fur 노치를 헤드 중심 기준 y 반전(142/146/116/124/112/109)으로 바로잡아 웃는 `ω` 입이 정방향입니다.
4. **`02_running` 하트 아이콘 Y축 반전 수정** — `PastelArt.CreateHeartIcon()` `ny = (y - 63.5f) / 44f`(두 이파리 위·뾰족한 끝 아래, 광택 왼쪽 위).
5. **캡처 SafeArea 시뮬레이션** — `SafeAreaFitter.EditorSafeAreaOverride/EditorScreenSizeOverride/ApplyAll()`, `-kikiCaptureSafeArea 120,144`(또는 `KIKI_CAPTURE_SAFEAREA`)로 1080×1920 캡처 7장(`01`~`06` + `07_character_select`)을 1656px SafeArea 상태로 렌더합니다.
6. **일시정지 중 점프 옵션 변경 시 화면 잘림/미표시 방어 (#50095, #50143)** — `OnSwipeJumpToggle/OnCloseSettings/OnResumePressed`에서 `Canvas.ForceUpdateCanvases()`, `SafeAreaFitter.ApplyAll()`, 카메라(`enabled`, `rect=(0,0,1,1)`, `orthographic=false`, FOV NaN/범위 클램프), `PausePanel/SettingsPanel` 정합성 복구(`GameManager.RecoverViewState`, `MenuController.EnsurePanelState`) + `[GameManager]`/`[MenuController]` 진단 로그. `SafeAreaFitter`는 0/화면 밖 `safeArea`를 전체 화면으로 폴백합니다.
7. **점수 등록 흐름 개선 (#50095, #50164)** — 게임오버 `내 점수 등록`은 POST 없이 순위/등록 화면으로 이동만 하고(`OnGoToSubmitScore`), 닉네임 입력칸 옆 `[등록]` 버튼(`BoardSubmitButton`)을 눌렀을 때만 1회 POST(`submittedForRun` 잠금 유지). 큰 버튼 줄은 `다시 달리기` 하나로 정리.
8. **버전** — `VERSION_CODE` 4→5, `versionName` 1.1.3.

## 조작

- 좌우 스와이프/드래그(화면 폭으로 정규화) 또는 ←/→ 키: 3차선 이동, 이동 중 몸 기울기
- **점프** (`PlayerController.TryJump`): 기본은 **위로 스와이프**, 설정에서 끄면 **화면 톡 치기**. 하단 안내 문구도 설정에 따라 `위로 스와이프` / `화면 톡 치기`로 바뀜(버튼이 아닌 반투명 힌트형). 에디터에서는 ↑/W/Space
  - 상자(1.12 m)·콘(1.18 m)·바리케이드(1.05 m) 위로 뛰어넘으면 충돌 판정이 해제됩니다(장애물 logical 높이 비교).
- 코인 먹기: 반짝임 + 효과음 + 짧은 진동 + 피버 게이지 충전
- 장애물 충돌: 하트 1개 소모, 진동 + 화면 흔들림 + 충돌음. 피버 중에는 무적(장애물 통과).
- 하트 3개를 모두 잃으면 게임 오버 → **내 점수 등록**(실시간 순위) / 다시 시작 / 순위 보기
- 상단 오른쪽 일시정지(Time.timeScale = 0), 일시정지·타이틀·게임오버에서 **설정**(BGM/SFX 분리, 점프 방식, 진동, 닉네임)과 **순위** 화면을 엽니다.

## v1.1.2 변경 요약

1. **HUD 정리 (#1·#6)** — 코인·하트·피버·점수 카드를 `HUDScores` 아래로 옮겨 `Playing`/`Paused`에서만 표시(타이틀의 `설정/순위` 붙음·게임오버 제목↔피버 `0%` 겹침 해소).
2. **피버 오라 강화 (#2)** — 쿼드 2.6→3.6m, 링 inner 0.50→0.30, 게이지 알파 `Lerp(0.18,0.55)`·피버 시 `0.75`.
3. **스와이프 안내 원 제거 (#3)** — 흰 셰브론 2겹 + 큰 글씨(`점프 / 위로 스와이프`·설정 연동).
4. **순위표 (#4·#5)** — 진입 시 내 줄(4~20위) 자동 스크롤로 12위를 첫 화면에 노출, 하단 입력칸 여백 +44px.
5. **점수 중복 등록 차단** — 한 판당 1회 등록 잠금(`submittedForRun`), 성공 시 두 등록 버튼 비활성 + `등록 완료`, 베스트 점수 폴백 재등록 시 `이미 등록된 최고 점수예요`, 새 판 시작/씬 재로드 시 해제.
6. **도움말 `?` + 4장 카드 (#8)** — `SettingsStore.HelpSeen`(첫 실행 1회 자동), Ready/Settings/Pause의 `?` 버튼, `이전/다음/시작하기` 카드 4장(`1/4`~`4/4`, 진행 점, 설정 연동 팁).
7. **10,000점마다 배경 테마 전환 (#9)** — `StageThemeController.cs`: 벚꽃 낮 → 황금 노을 → 파스텔 별밤(달·별) → 무지개 축제(무지개·색종이), 1.2s Lerp + 2.4s 진입 배너.
8. **무음 해제·복귀 소리 버그 (#11)** — `SoundFx.EnsureBgmPlaying()/RefreshAudioNow()`, `OnApplicationPause/Focus` 복구, 일시정지 재개·BGM/SFX 토글 즉시 반영, 상태 변화 1줄 `[SoundFx]` 진단 로그.

## v1.1.1 변경 요약 (dev-main seq 640 · 645 · 841)

1. **근경 속도감·원경 원근 스크롤/재활용** — `CurveFollower.cs`에 `scrollWithWorld`/`scrollFactor`/`recycleMinZ`/`recycleSpan`을 추가해 나무·울타리·꽃·덤불이 도로 속도로 플레이어 앞으로 지나가고 끝에 닿으면 앞으로 재활용됩니다(타이틀 배경은 정지). 성·풍차는 `scrollFactor 0.15`로 느리게 원근 이동합니다.
2. **UI 겹침·대비·상자 얼굴·컷아웃 안전 영역**
   - `02_running` HUD 재배치: 좌상단 코인/하트, 중앙 상단 흰 카드 점수, 우상단 일시정지·최고 리본, 3번째 줄 무지개 피버 바 — 겹침 없음.
   - `05_gameover` 점수/최고를 흰 결과 카드 안에 배치해 토끼 배와 겹치지 않음.
   - 상자 앞면 얼굴: 내장 큐브의 −Z 면에서 위아래 뒤집혀 보이던 문제를 **정방향 UV의 전용 쿼드 메시**(`CreateQuadMeshAsset`)로 교체.
   - 도로 알베도를 진한 파스텔 핑크로 낮추고(`PastelArt.CreateRoadTexture`) 흰 점선·발자국을 굵고 진하게.
   - `SafeAreaFitter.cs` + `SafeArea` 루트 컨테이너로 모든 UI를 `Screen.safeArea` 안쪽에 배치.
3. **누락 `.meta` 4개 추가** — `CloudDrift.cs.meta`, `CurveFollower.cs.meta`, `CurvedGridMesh.cs.meta`, `TrackCurve.cs.meta`(+ 새 스크립트 5개 `.meta`).
4. **태그 릴리스 Fail-fast** — `NeonRunnerBuilder.IsTagReleaseBuild()`(GITHUB_REF_TYPE=tag / refs/tags/)일 때 키스토어가 없거나 Kiki 모델이 없으면 디버그 서명·플레이스홀더로 폴백하지 않고 오류 로그 후 `Exit(1)`로 중단합니다.
5. **logical X 충돌·코인 판정 + 초반 카메라 bob** — `ObstacleMover`/`CoinPickup`/`PlayerController.TryHitObstacle`이 곡선 오프셋 없는 `LogicalX`로 비교합니다. `CameraController`의 bob/sway는 `Mathf.Lerp(0.55f, 1f, speedT)`로 시작 속도에서도 흔들림을 유지합니다.
6. **도로 무늬 방향 수정** — `RoadScroller` UV 오프셋을 `+=`로 바꿔 무늬가 플레이어 쪽(−Z)으로 흘러 앞으로 달리는 방향으로 동작합니다. 피버 중에는 `GameManager.WorldSpeed`(×1.16)로 빨라집니다.
7. **점프** — `PlayerController` 중력/쿨다운/애니메이션 처리, 장애물 높이 비교로 뛰어넘기, 설정 스위치(`위로 스와이프 점프`)와 하단 힌트 문구 연동.
8. **BGM + SFX 분리** — `SoundFx.SynthesizePastelBgm()`이 라이선스 문제 없는 파스텔 칩튠 루프(C–G–Am–F, 112 bpm, 8마디)를 런타임 합성하고, 설정에서 `BGM`/`SFX` 각각 토글+볼륨(PlayerPrefs 저장)을 가집니다. 토글을 끄면 해당 슬라이더는 회색·비활성(`Slider.interactable=false`). Android 무음/진동 링거 모드는 `AudioManager.getRingerMode()`로 감지해 무음=음소거, 진동=35% 감쇠(이어폰 연결 시 정상), `진동` 토글은 `VibrationHelper`에서 반영.
9. **피버(Fever)** — 코인(+5.5)·장애물 회피(+7)로 게이지 0~100%, 100%에서 8초간 피버 발동(점수 ×2, 코인 +50점, 장애물 통과 무적, 이동 속도 ×1.16, FOV 상승). HUD에 무지개 게이지 바+`%`, 토끼 뒤(+Z) 반투명 무지개 오라(`renderQueue 2450`·ZWrite Off라 장애물이 항상 위에 그려짐).
10. **순위 실시간 연동** — `LeaderboardClient.cs`: `POST https://jini-talk.jinisoft.workers.dev/api/rabbit-run/scores` (`{"nickname":"...","score":1234}`, 빈 닉네임은 서버 랜덤 생성, 점수 0~999999999, 닉네임 16자), `GET .../api/rabbit-run/scores?limit=20`. 모든 실패(429/400/오프라인/파싱)는 상태 문구로 안내하고 게임을 멈추지 않습니다.
11. **순위 화면(B안)·설정 팝업** — `MenuController.cs`가 확정 B안(풀스크린 파스텔 보드: 상단 `내 최고점 | 내 순위` 카드, 1~3위 포디움, 4~20위 스크롤 리스트 `나` 배지, 20위 밖이면 TOP 20 아래 내 줄 고정, 상단 닫기 ✕, 하단 닉네임 입력+`랜덤`, `내 점수 등록`, `다시 달리기`)과 설정 팝업을 제어합니다. 게임오버 패널에도 `내 점수 등록` 버튼이 있습니다.

## 3D 카메라 연출 (dev-main seq 617)

- **시작 화면**: 카메라가 Kiki 앞쪽 3/4 각도에서 얼굴을 비추며 천천히 좌우로 흔들림
- **게임 시작**: `orbitT 0→1`(1.7초 SmoothStep)로 Kiki 주위를 약 180° 돌아 뒤쪽 추격 카메라로 이동
- **달리는 중**: 걸음/핸드헬드 흔들림(속도 연동, 초반에도 유지), 속도에 따라 FOV 50°→62° 확대(피버 시 +), 차선 추적은 지연(`followLag`) + 스무스
- **좌우 이동**: 이동 방향 반대로 카메라 롤(±6.5°, `LaneVelocityNormalized`)
- **충돌**: 위치 + 회전 셰이크 임펄스 (`TriggerShake`)
- **게임 오버**: `orbitT 1→0`으로 다시 Kiki 앞쪽으로 회전해 `@pain` 얼굴을 보여줌

## 3D 월드 깊이 효과 (dev-main seq 618 + v1.1.1)

- **곡선 도로·오르막/내리막**: `TrackCurve`가 `OffsetX(d)`(좌우 곡선)+`OffsetY(d)`(경사)를 정의하고, 도로/연석/잔디 메시(`CurvedGridMesh`)·가로수/울타리/꽃/풍차/성(`CurveFollower`)·장애물·코인·플레이어·카메라가 모두 같은 위상(`GameManager.Travelled`)으로 휘어짐
- **근경 속도감**: 도로 연석 줄무늬·점선·발자국(플레이어 쪽으로 흐름), 울타리 세그먼트·벚꽃나무·꽃·근접 덤불이 스크롤·재활용되며 지나감
- **원경 느린 원근**: 구름(CloudDrift), 열기구(BalloonBobber), 성·풍차(느린 패럴랙스), 언덕
- **파티클**: 코인 획득 반짝임(`CoinSparkleFX`), 달릴 때 발밑 먼지(`FootDustFX`, 속도 연동 방출)
- **실시간 그림자**: Directional Light `LightShadows.Soft` + URP `shadowDistance 62`·2 cascades·2048 shadow map
- **원근감**: 원근 카메라 + 속도 연동 FOV, 장애물이 가까워질수록 크게 보임

## 빌드 & 릴리스

- **일일 1회 묶음 정책**: `.github/workflows/build.yml`은 **`v*` 태그 푸시에서만** Android APK를 빌드합니다(같은 커밋을 `main`에 함께 푸시해도 두 번째 CI 빌드가 돌지 않음). 수동 빌드는 `workflow_dispatch`.
  - 태그 릴리스에서는 키스토어·Kiki 모델 누락 시 빌드를 중단(fail-fast)합니다. 일반 로컬 빌드만 디버그 서명·플레이스홀더 폴백.
- **버전 단일화**: `v1.1.1` 태그 → `APP_VERSION=1.1.1`, `VERSION_CODE` 파일 → `APP_VERSION_CODE=3`을
  game-ci `version` / `androidVersionCode` 입력으로 넘기고(`-buildVersion`/`-androidVersionCode` CLI 인자), `NeonRunnerBuilder`가 이를 읽어 `PlayerSettings.bundleVersion` / `bundleVersionCode`에 기록
- **서명**: 전용 release 키스토어(`neonrunner`, RSA 2048, SHA-256 `F6:34:56:66:…:8F:E2:5C`)를
  GitHub Actions 시크릿 `ANDROID_KEYSTORE_BASE64` / `ANDROID_KEYSTORE_PASSWORD` / `ANDROID_KEY_PASSWORD`로만 보관하고
  game-ci `androidKeystoreName`/`androidKeystoreBase64`/`androidKeystorePass`/`androidKeyaliasName`/`androidKeyaliasPass` 입력으로 전달(저장소에 커밋하지 않음). 태그 푸시면 `kiki-runner-apk` 아티팩트와 GitHub Release에 APK를 자동 업로드합니다.
- **에디터 캡처**(1080×1920, `builds/screenshots/` 아티팩트 `kiki-runner-screenshots`): `01_title.png`, `02_running.png`, `03_settings.png`, `04_leaderboard.png`, `05_gameover.png`, `06_help.png`, `07_character_select.png` — 빌드 전 `TryCaptureScreenshots()`가 `Camera.Render()`로 렌더(순위/설정/캐릭터 캡처는 네트워크 없이 확인용 샘플 데이터). v1.1.3부터 `-kikiCaptureSafeArea 120,144`로 40dp/48dp 인셋의 1656px SafeArea를 시뮬레이션합니다.
- Unity 라이선스(`UNITY_LICENSE` .ulf) 만료일: **2027-01-08** — 만료 전 재활성화 필요.

## Plumberry Plains Vol. 2 라이선스

- 출처: [Plumberry Plains Vol. 2 — ChibiPup](https://chibipup.itch.io/plumberry-plains-vol-2-even-more-free-animal-friends-for-your-village)
- 상업용·수정·빌드 임베드 허용 / **원본 파일 재배포 금지**
- 이 저장소는 공개이므로 원본 FBX/PNG를 커밋하지 않고, CI 빌드 단계에서 `Tools/fetch_kiki.py`가 itch.io 공식 무료 다운로드로
  받아 `Assets/Models/Characters/<id>/`에 넣은 뒤 빌드합니다(APK에만 컴파일 임베드). 자세한 내용은 `Assets/Models/Characters/ATTRIBUTION.md`.
- BGM/SFX는 모두 코드로 합성한 자체 생성 음원이라 외부 라이선스가 없습니다.

## 스크립트 구성 (`Assets/Scripts/`)

| 파일 | 역할 |
| --- | --- |
| `GameManager.cs` | 상태(Ready/Playing/Paused/GameOver), 점수·코인·하트, 최고 점수, **피버 게이지/모드**, 더티체크 HUD, 60fps·세로 고정 강제, 점프 힌트 문구 |
| `PlayerController.cs` | 3차선 스와이프/드래그, **점프(위로 스와이프/톡 치기)**, 기울기·바운스, 하트/무적, logical X·높이 충돌, Kiki Animator |
| `ObstacleSpawner.cs` | 거리 기반 스폰, 장애물·코인 오브젝트 풀 |
| `ObstacleMover.cs` | FixedUpdate 이동 + z-구간 스윕 충돌(logical X·높이), 회피 시 피버 충전 |
| `CoinPickup.cs` | 풀링 코인 회전·스윕 수집(logical X) |
| `CameraController.cs` | 카메라 연출(앞↔뒤 궤도, 속도/피버 FOV, 흔들림, 반대 롤, 충돌 셰이크) |
| `TrackCurve.cs` | 곡선 도로·언덕의 공용 오프셋 함수(좌우 X + 상하 Y) |
| `CurvedGridMesh.cs` | 도로·연석·잔디 스트립 메시를 매 프레임 `TrackCurve`로 굽힘 |
| `CurveFollower.cs` | 나무·울타리·꽃·덤불·풍차·성을 곡선에 맞추고, 근경은 스크롤·재활용 / 원경은 느린 패럴랙스 |
| `CloudDrift.cs` | 원경 구름의 느린 표류·흔들림 |
| `RoadScroller.cs` | 도로·연석 UV 스크롤(플레이어 쪽으로 흐르는 방향, `Mathf.Repeat(offset, 1f)`) |
| `SoundFx.cs` | 런타임 합성 SFX + **파스텔 BGM 루프**, BGM/SFX 분리 볼륨, 무음·진동 링거 모드 대응 |
| `VibrationHelper.cs` | Android Vibrator 짧은 진동(코인·점프·피버) + `Handheld.Vibrate()`(충돌), `진동` 설정 반영 |
| `SettingsStore.cs` | BGM/SFX/진동/점프 방식/닉네임/마지막 등록 기록/선택 캐릭터(`KIKI_CHARACTER`) PlayerPrefs 저장 |
| `CharacterCatalog.cs` | Plumberry Plains Vol. 2 10종 캐릭터 카탈로그(id·모델 폴더·이름·종족·성격·기본 여부) |
| `LeaderboardClient.cs` | jini-talk Worker v1.0.50 `/api/rabbit-run/scores` 등록·조회(UnityWebRequest, 오류 안내) |
| `MenuController.cs` | 설정 팝업 + 순위 화면(B안) + 점수 등록/랜덤 닉네임/내 순위 표시 + 10종 캐릭터 보드(v1.1.3) |
| `SwitchToggle.cs` | 설정 팝업의 알약형 ON/OFF 스위치 |
| `SafeAreaFitter.cs` | `Screen.safeArea`에 맞춘 컷아웃 안전 영역 컨테이너 |
| `WindmillSpinner.cs` / `BalloonBobber.cs` | 풍차 날개 회전, 열기구 부유 |

## 에디터 구성

- `Assets/Editor/NeonRunnerBuilder.cs` — 전체 씬/UI/프리팹/머티리얼 생성 + Android APK 빌드 + 에디터 스크린샷 캡처
- `Assets/Editor/PastelArt.cs` — 도로·연석·상자·바리케이드·코인·하트·버튼·카드·무지개 바·오라 등 파스텔 텍스처/스프라이트 절차 생성
- `Assets/Fonts/Jua-Regular.ttf` — SIL OFL 한글 폰트(주아), 라이선스 `Jua-Regular-OFL.txt`
- `Assets/TextMesh Pro/` 삭제 — TMP를 쓰지 않고 legacy `UnityEngine.UI.Text` + 주아 폰트로 렌더

## 이전 검토 의견(#569 1~9번) 반영 요약

1. 버전 단일화 — `APP_VERSION`/`APP_VERSION_CODE` 환경변수 사용 (`NeonRunnerBuilder.cs` `PrepareAndroidSettings`)
2. 고정 release 키스토어 — `PlayerSettings.Android.useCustomKeystore` + GitHub 시크릿의 전용 JKS
3. 충돌 터널링/60fps — `ObstacleMover`/`CoinPickup` FixedUpdate + 스윕 z-구간, `GameManager.Awake`에서 `Application.targetFrameRate = 60`, `QualitySettings.vSyncCount = 0`
4. 라이선스 만료 2027-01-08 보고
5. `.meta` 커밋(스크립트·폰트·에디터·문서), 중복 `Assets/TextMesh Pro/` 제거
6. HUD 더티체크(`GameManager.RefreshHud`), 오브젝트 풀(`ObstacleSpawner`), 거리 기반 스폰으로 밀도 증가 완화
7. 드래그 `Screen.width` 정규화(`PlayerController.AccumulateDrag`), UV 오프셋 `Mathf.Repeat` (`RoadScroller`)
8. `EditorApplication.Exit`은 `Application.isBatchMode`일 때만 (`ExitOnlyInBatchMode`)
9. `build.yml` — `permissions: contents: write`, 태그 시 Release 업로드, concurrency 취소, 최신 메이저 액션, `Assets/**`·`ProjectSettings/**` 캐시 키

## 초기 실행 위아래 거꾸로 버그 원인

`ProjectSettings/ProjectSettings.asset`의 `defaultScreenOrientation: 1`은 `UnityEditor.UIOrientation` 직렬화 값으로
**1 = PortraitUpsideDown**(0 = Portrait)이었습니다. 0으로 고치고 `NeonRunnerBuilder`에서
`PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait` + `allowedAutorotate*` 강제,
런타임 `GameManager.Awake`에서 `Screen.orientation = ScreenOrientation.Portrait` / `autorotateToPortraitUpsideDown=false`를 적용했습니다.
