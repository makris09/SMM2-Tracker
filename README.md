# SMM2 Tracker

Windows에서 OBS 캡처 화면을 분석해 슈퍼 마리오 메이커 2 플레이 기록을 저장하고, 통합 브라우저 오버레이에 표시하는 .NET 9 WPF 앱입니다.

## Windows x64에서 빌드

PowerShell 7, .NET 9 SDK, 64비트 MinGW-w64의 `g++`가 필요합니다. 저장소 최상위에서 실행하세요.

```powershell
./scripts/build-death-detector.ps1
dotnet publish ./src/Smm2ChallengeTracker.App/Smm2ChallengeTracker.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o runtime-package
./runtime-package/Smm2ChallengeTracker.App.exe
```

첫 명령이 만드는 `smm2-death-detector.dll`을 실행 파일과 같은 폴더에 두세요. OBS 플러그인으로 설치할 필요는 없습니다. 배포할 때는 라이선스 파일을 포함한 출력 폴더를 함께 사용합니다.

### OCR 설정

- 기본 경로는 `C:\Program Files\Tesseract-OCR\tesseract.exe`입니다. Tesseract와 영어, 한국어, 일본어 언어 데이터를 설치하고 앱 설정에서 경로를 확인하세요.
- PaddleOCR를 쓰려면 Python 가상 환경에 아래 패키지를 설치하고 인터프리터 경로를 등록하세요. 경로 파일이 있으면 PaddleOCR를 우선 사용합니다. 모델을 처음 받을 때 인터넷 연결이 필요합니다.

```powershell
py -m venv work/venv
./work/venv/Scripts/python.exe -m pip install paddlepaddle==3.2.2 paddleocr==3.3.3 paddlex==3.3.13
(Resolve-Path ./work/venv/Scripts/python.exe).Path | Set-Content ./runtime-package/ocr/python-path.txt -Encoding utf8
```

## OBS 연결과 플레이 기록

OBS의 도구 → WebSocket 서버 설정에서 서버를 켭니다.

앱의 설정에서 OBS 주소와 캡처보드 소스를 지정하고 저장합니다. OBS 암호는 이번 실행에만 사용합니다.

설정 → 오버레이 주소 · 배치 프리셋에서 통합 오버레이 주소를 복사해 같은 PC의 OBS 브라우저 소스에 넣습니다. 브라우저 소스의 너비와 높이를 배치 편집기의 해상도와 맞춥니다.

메인 화면에서 캡쳐 시작을 누르면 OBS에 연결하고 게임 화면 인식을 시작합니다.

왼쪽의 플레이 기록을 열면 전체 기록이 최신 시작 일시순으로 표시됩니다. 한 페이지에 10개씩 표시됩니다. 검색창에는 코드, 제목, 만든 사람, 모드 또는 날짜를 입력하세요.

표의 열 제목을 누르면 해당 항목순으로 정렬되고 다시 누르면 방향이 바뀝니다. 캡쳐 중의 최신 기록은 새로고침을 눌러 확인합니다.

게임 정보에서 오버레이 프리셋을 선택하고 적용할 수 있습니다.

## 개발자가 이어서 작업할 때

| 작업 | 관련 파일 |
| --- | --- |
| 캡처, OBS 연결, 인식 이벤트 처리 | [CourseTrackingService.cs](src/Smm2ChallengeTracker.App/Services/CourseTrackingService.cs) |
| 맵 코드, 시작 화면, 목숨 인식 | [CourseVision.cs](src/Smm2ChallengeTracker.App/Services/CourseVision.cs), [PaddleOCR 워커](src/Smm2ChallengeTracker.App/Ocr/worker.py) |
| 회차, 사망, 어마챌 상태와 누적 기록 | [CourseTracker.cs](src/Smm2ChallengeTracker.App/Services/CourseTracker.cs) |
| 사망 감지기와 C# 연결 | [C++ 코어](third-party/obs-smm2-deathcount), [HudDeathDetector.cs](src/Smm2ChallengeTracker.App/Services/HudDeathDetector.cs) |
| 오버레이와 배치 편집 | [Web](src/Smm2ChallengeTracker.App/Web), [CourseLayoutWindow.cs](src/Smm2ChallengeTracker.App/CourseLayoutWindow.cs) |
| 회귀 검사 | [CourseVerification.cs](src/Smm2ChallengeTracker.App/Services/CourseVerification.cs) |

- 사망은 내장 감지기의 `HudRestart`만 집계합니다. 일반 재시작 버튼이나 시작 화면 감지로 추가 집계하지 않습니다.
- 맵 코드는 한 화면에서 세 가지 방식으로 읽어 두 결과가 일치할 때 확정합니다. 미클리어 맵은 기존 기록을 이어가고 클리어한 맵은 새 회차를 시작합니다.
- 어마챌 클리어는 현재 시작 화면에서 어마챌로 확인한 맵에만 1을 더합니다. OCR 값과 기존 값이 3 이상 차이 나면 다음 캡처에서 한 번 더 확인합니다. 두 결과가 다르면 기존 값을 유지합니다. 감소는 진입 시의 0만 허용합니다.

## 검증과 기여

게시용 빌드 후 저장소 최상위에서 다음 명령을 각각 실행합니다. 기능 검사에는 기본 경로의 Tesseract가 필요합니다. 테스트 데이터는 `work` 아래에 분리됩니다.

```powershell
./scripts/verify-video-update.ps1 -Published
./scripts/verify-video-update.ps1 -Published -Smoke
./scripts/publish-verified-update.ps1
```

검사 보고서는 `docs/verification` 아래에 생성됩니다. 개인 리플레이와 추가 테스트 이미지는 포함하지 않았습니다. 로컬에서 빌드와 테스트를 마친 뒤 기능별 브랜치에서 변경 사항과 재현 절차를 적어 풀 리퀘스트를 보내세요. OBS 비밀번호, 플레이 기록, 캡처 원본, 로컬 경로 파일은 커밋하지 마세요.

## 외부 구성 요소

- [obs-smm2-deathcount 0.2.0](third-party/obs-smm2-deathcount)에는 [GPL v2](third-party/obs-smm2-deathcount/LICENSE)가 동봉돼 있습니다. Tracker에서 캡처 주기에 맞춘 샘플 처리와 DLL 연결 코드를 사용합니다.
- Noto Sans KR의 [글꼴 라이선스](src/Smm2ChallengeTracker.App/Assets/NotoSansKR-OFL.txt)를 포함합니다.
- 게임 화면 인식용 이미지와 아이콘은 각 권리자에게 권리가 있습니다. Tracker 자체 코드의 별도 공개 배포 라이선스는 지정하지 않았습니다.
