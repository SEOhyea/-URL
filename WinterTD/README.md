# ❄️ Winter TD

WC3 유즈맵 「솔져타워」에서 모티브를 얻은 **모바일(세로) 탑다운 타워 전쟁** 게임 — Unity 프로젝트.
탑을 지어 내 **겨울 화로**를 지키고, 병영을 지어 다음 상대에게 병사를 보낸다. 최대 8인, 최후의 1인이 승리.

- **싱글 모드**: AI 1~7명 (난이도 3단계, 성향 4종), 1x/2x 배속
- **멀티 모드**: 빠른 대전 / 방 코드, 빈자리 AI 자동 채움, **TFT처럼 상대 전장 실시간 관전**
- 기획서: [`Docs/GDD.md`](Docs/GDD.md) · 에셋 파이프라인: [`Docs/AssetPipeline.md`](Docs/AssetPipeline.md)

![assets](Docs/images/asset_preview.png)

## Unity 프로젝트에 넣기 (Unity 6 권장, 2022.3 이상)
1. 이 폴더의 `Assets/` 안의 `Scripts`, `Art` 폴더를 내 Unity 프로젝트의 `Assets/`에 그대로 복사한다.
   (새 프로젝트라면 이 `WinterTD` 폴더 전체를 Unity Hub ▸ Add ▸ Add project from disk 로 열어도 된다)
2. Package Manager에 **uGUI** (`com.unity.ugui`)가 있는지 확인한다 (기본 템플릿에는 포함).
3. 상단 메뉴 **Winter TD ▸ Setup Main Scene** → `Assets/Scenes/Main.unity` 생성, 세로 화면 설정 완료.
4. ▶ Play. Game 뷰 해상도를 **1080×1920 (세로)** 로 두면 폰과 같은 화면이 된다.
5. 한글 폰트: `NotoSansKR` 폰트 파일을 `Assets/Fonts/`에 넣고 3번을 다시 누르면 자동 지정된다.

> 아트/사운드가 없어도 기본 도형으로 바로 플레이된다. 에셋을 추가한 뒤에는 **Winter TD ▸ Rebuild Catalogs**.

## 멀티 서버 실행 (PC, .NET 8)
```bash
dotnet run --project Server/RelayServer -- 7777
```
- 같은 Wi-Fi의 폰에서 테스트: 씬의 `WinterTD` 오브젝트 ▸ `Server Host`에 PC의 IP 입력 (Windows 방화벽에서 7777 허용).
- 인터넷 서비스: 같은 서버를 저렴한 VPS에 올리면 된다 (TCP 7777).

## 테스트 (Unity 없이)
```bash
dotnet run --project Tests/SimTests
```
고정소수점·맵·명령 검증, 봇 8인전 결정론(같은 시드 → 매 턴 해시 일치), 30판 밸런스 통계,
실제 TCP 서버 + 클라이언트 2명으로 동기화·위조 차단·접속 끊김 처리를 검사한다.

## 구조
```
Assets/Scripts/
  Core/   결정론적 시뮬레이션 (Unity 비의존) — Fix(고정소수점), Board, Match, BotBrain, Defs(밸런스 수치)
  Net/    락스텝 — LockstepRunner(싱글/멀티 공통), LocalTurnSource(싱글), TcpTurnSource(멀티), Protocol
  Game/   Unity 화면 — WinterTDApp(진입점·메뉴), BoardView, GameHud, CameraRig, Audio/Fx/VideoDirector
  Editor/ 씬 자동 셋업, 카탈로그 자동 연결, FBX/오디오 임포트 설정
Assets/Art/Models/   Blender 생성 FBX 34개
Server/RelayServer/  .NET 릴레이 서버 (같은 Core 코드로 검증)
Tests/SimTests/      헤드리스 테스트
Tools/blender/       절차적 모델 생성 스크립트
Tools/prompts/       Wan2.2 / Qwen3-TTS / ACE-Step / Stable Audio 프롬프트 매니페스트
```
