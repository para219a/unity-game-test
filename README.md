# unity-game-test

Unity 3D (URP) **네온 로우폴리 Endless Runner** 테스트 프로젝트입니다.
Unity 2022.3 LTS / Unity 6(URP) 호환 스크립트 6종과 씬 세팅 가이드를 담고 있습니다.

## 스크립트 구성 (`Assets/Scripts/`)

| 파일 | 역할 |
| --- | --- |
| `GameManager.cs` | 게임 상태(`Ready`/`Playing`/`GameOver`), 점수·최고 점수(PlayerPrefs), 난이도 상승, 재시작, UI 연동 |
| `PlayerController.cs` | 키보드·터치/마우스 드래그 이동, 기울어짐(Tilt/Roll), 충돌 처리 |
| `ObstacleSpawner.cs` | 난이도 연동 장애물 생성(레인/랜덤) |
| `ObstacleMover.cs` | 장애물 이동 및 자동 제거 |
| `CameraController.cs` | 플레이어 추적 카메라, 게임 오버 흔들림 |
| `RoadScroller.cs` | 도로 텍스처 오프셋 스크롤(난이도 연동) |

## Unity 에디터 세팅 체크리스트 (URP)

### 1) Hierarchy 구성
- `GameManager` (빈 오브젝트) → `GameManager.cs` 부착, UI/Camera 연결
- `ObstacleSpawner` (빈 오브젝트) → `ObstacleSpawner.cs` 부착, `ObstaclePrefabs` 연결
- `Player` (Position `(0, 0.75, 0)`) → `PlayerController.cs`
  - 자식 `Visual` (Cube / 우주선 로우폴리 메쉬) → `visualModel`에 연결
  - 자식 `CrashFX` (ParticleSystem, Play On Awake 해제) → `crashEffect`에 연결
- `Road` (Plane 또는 Stretched Cube, Scale `(1, 1, 16)`, Position `(0, 0, 30)`) → `RoadScroller.cs`
- `Main Camera` → `CameraController.cs` 부착, `Target`에 `Player` 연결, **Post Processing 체크 ON**
- `Global Volume` (Volume → Global)
- `Canvas` (Screen Space - Overlay)
  - `ScoreText`, `BestScoreText` (TMP_Text)
  - `ReadyPanel` (선택)
  - `GameOverPanel` (`FinalScoreText`, `RestartButton` OnClick → `GameManager.RestartGame()`)

### 2) 태그 및 물리 설정
- Tag `Obstacle` 생성 후 장애물 프리팹 루트에 지정
- `Player`: `Collider` (**Is Trigger OFF** 또는 ON) + **`Rigidbody`** (`Use Gravity OFF`, `Is Kinematic ON`)
- `Obstacle` 프리팹: `Collider` (**Is Trigger ON**) + `ObstacleMover.cs` (또는 Spawner가 자동 추가)
- *Tip: Unity 6에서 새 프로젝트는 Input System만 켜져 있을 수 있으니, `Project Settings → Player → Active Input Handling`을 **`Both`**로 바꾸면 위 키보드·터치 코드가 바로 동작해요.*

### 3) URP Global Volume & Lighting/Fog
- `Main Camera`: Environment → Background Type `Solid Color` (예: `#050712`)
- `Window → Rendering → Lighting → Environment`:
  - **Fog 체크 ON**, Mode `Exponential Squared`, Color `#070B1C`, Density `0.028`
- `Global Volume` Profile (`Add Override`):
  - **Bloom**: Threshold `0.9`, Intensity `1.2`, Scatter `0.65`
  - **Color Adjustments**: Post Exposure `0.2`, Contrast `18`, Saturation `20`
  - **Vignette**: Intensity `0.35`, Smoothness `0.4`
- 머티리얼 (URP Lit):
  - 플레이어: Base `#00E5FF`, **Emission ON** (`#00E5FF`, Intensity `2.5`)
  - 장애물: Base `#FF1E6E`, **Emission ON** (`#FF1E6E`, Intensity `3.0`)
  - 도로: 어두운 그리드 텍스처 + Base `#0A0F24` (Tiling `X: 1, Y: 8`)
