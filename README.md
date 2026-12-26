# SMM2 Tracker

**한국어** | [English](README.en.md)

[![Download for Windows x64](https://img.shields.io/badge/Download-Windows%20x64-166534?style=for-the-badge)](https://github.com/makris09/SMM2-Tracker/releases/latest)

Windows에서 슈퍼 마리오 메이커 2의 맵별 플레이 시간과 사망 횟수를 기록하고 OBS 브라우저 소스에 표시합니다. 어디까지 마리오 챌린지(어마챌)에서는 목숨과 누적 클리어 수도 추적합니다.

## 다운로드 및 실행

**Windows 64비트용 배포판은 직접 빌드하거나 .NET을 따로 설치할 필요가 없습니다.**

1. [최신 릴리스](https://github.com/makris09/SMM2-Tracker/releases/latest)의 **Assets**에서 파일 이름이 `-Windows-x64.zip`으로 끝나는 ZIP을 받으세요. `Source code (zip)`에는 실행 파일이 없습니다.
2. 쓰기 권한이 있는 폴더에 압축을 모두 풀어 주세요.
3. `Smm2ChallengeTracker.App.exe`를 실행하세요. `smm2-death-detector.dll`은 실행 파일과 같은 폴더에 두세요. OBS에 따로 설치할 필요는 없습니다.

## 언어 설정

기본값은 **Windows 설정 따르기**입니다. Windows 표시 언어가 한국어이면 한국어로 열리고 그 외에는 영어로 열립니다. 언어 설정이 없던 버전에서 업데이트해도 마찬가지입니다.

**설정 → 언어**에서 **한국어** 또는 **English**를 선택하고 트래커를 다시 열면 관리 화면과 방송 오버레이의 언어가 바뀝니다. 영어 화면에서는 **Settings → Language**에서 바꿀 수 있습니다. 맵 제목과 제작자 이름, 메모, 글자 인식 언어는 그대로 유지됩니다.

## 방송 전에

1. OBS에서 **도구 → WebSocket 서버 설정**을 열어 서버를 켜세요. 트래커의 **설정**에 주소와 암호를 입력하고 **소스 불러오기**를 누르세요. 암호는 기본적으로 앱을 닫을 때까지만 사용합니다.
2. **게임 화면 소스**에서 캡처보드의 비디오 캡처 장치를 선택하세요. 설정은 입력을 마치면 자동으로 저장됩니다. 게임 화면 전체가 16:9로 보여야 합니다. 채팅이나 후원이 합쳐진 장면을 선택하면 글자나 암전이 가려질 수 있습니다.
3. **오버레이 → 배치 편집**에서 필요한 요소를 추가하세요. 누적 기록을 띄우려면 **어마챌 클리어 수**를 선택하세요. **방송에 적용**을 누른 뒤 **주소 복사**로 가져온 주소를 같은 PC의 OBS 브라우저 소스에 붙여 넣으세요. 너비와 높이는 주소 아래에 표시된 해상도에 맞추세요.
4. 맵 시작 화면이 나오기 전에 **게임 정보 → 캡처 시작**을 누르세요. 맵 코드가 뜨고 사망 횟수와 시간이 갱신되는지 확인하세요.

캡처를 시작하거나 중지하려면 **게임 정보**에서 오른쪽 **캡처** 버튼을 누르세요. 다른 화면에서는 왼쪽 메뉴 아래에 같은 버튼이 있습니다. 창을 좁히면 메뉴 이름이 숨겨집니다. 아이콘에 마우스를 올리면 이름이 보입니다. 맵을 플레이하다가 캡처를 멈추면 마지막 기록이 흐려지고 점수판에 **캡처 중지됨**이 나타납니다. 캡처를 다시 시작하면 사라집니다.

트래커는 OBS에 선택한 소스의 스크린샷을 요청합니다. 게임과 채팅, 후원이 각각 다른 소스라면 게임만 읽습니다. 이미 한 영상에 합쳐진 오버레이를 자동으로 지우지는 않습니다.

### OBS 암호 기억하기

개인 PC에서는 **이 PC에 암호 기억**을 선택하고 **소스 불러오기** 또는 **캡처 시작**을 누르세요. OBS가 암호를 요청하고 인증에 성공한 경우에만 이 PC의 현재 Windows 계정에 저장됩니다. 다른 설정과 달리 암호는 입력만으로 저장되지 않습니다.

암호는 서버 주소별로 [Windows 자격 증명 관리자](https://learn.microsoft.com/en-us/windows/win32/api/wincred/ns-wincred-credentialw)에 보관합니다. 트래커의 설정 파일과 방송 데이터에는 암호를 쓰지 않습니다. 다른 사람과 Windows 계정을 함께 쓴다면 암호 기억을 꺼 두세요. 저장한 암호를 지우려면 해당 주소를 선택하고 **저장한 암호 삭제**를 누르세요. OBS 서버의 암호는 그대로 유지됩니다.

### 캡처 간격

기본값은 0.5초입니다. 암전이 이보다 짧으면 두 번의 캡처 사이에 지나갈 수 있습니다. 재시작이 자주 빠지면 **짧은 화면 전환 감지**를 켜 보세요. 사망 표시나 일시 정지 메뉴가 보일 때와 지도가 뜰 때 등에 잠시 0.1초 간격으로 읽습니다. 단서를 놓치면 간격을 줄이지 못할 수 있습니다.

일정한 간격으로 더 자주 읽으려면 0.2초나 0.1초를 설정할 수 있습니다. 간격이 짧을수록 OBS가 더 자주 화면을 캡처합니다. 방송 전에 실제 장면에서 OBS 통계와 트래커의 캡처 상태를 확인하세요.

## 숫자가 바뀌는 기준

- **일반 맵**에서는 암전 전후의 게임 화면과 사망 표시, 재시작 메뉴, 타이머 변화를 함께 봅니다. 문이나 토관으로 이동할 때 생기는 암전만으로 사망을 더하지 않습니다.
- **어마챌**에서는 같은 맵의 짧은 재도전 화면도 확인합니다. 사망한 뒤 부활 전에 스킵하면 확인된 사망 1회를 직전 맵에 남깁니다. 단순 스킵은 0회입니다. 처음 보는 맵은 0회부터 시작합니다.
- **스위치 녹화 영상**의 재생 버튼을 확인하면 재생 구간의 사망과 지도를 집계에서 제외합니다. 버튼이 가려지거나 다른 재생 화면을 쓰면 구분하지 못할 수 있습니다.
- **어마챌 클리어 수**는 보라색 지도에 나온 숫자를 여러 시점에 걸쳐 확인합니다. 맵을 클리어하면 해당 맵의 기록을 먼저 마치고 지도에서 확인한 총합을 방송에 반영합니다. 목숨 수나 클리어 문구만으로 1을 더하지 않습니다.
- **미확인 숫자**가 나오면 방송에는 마지막으로 확인한 값을 유지합니다. 처음 확인하기 전에는 `—`로 표시합니다. 이전 버전에서 자동으로 저장한 숫자도 첫 지도에서 다시 확인합니다. 수동으로 정정한 값은 유지합니다.

숫자가 줄거나 한 번에 2클 이상 늘면 **게임 정보**에 주황색 안내가 뜹니다. 예를 들어 방송에 508클이 보이고 지도에서 512클을 읽었다면 **508클 유지** 또는 **512클로 정정**을 누르세요. 새 값을 직접 적으려면 **직접 입력…**을 누르고 숫자를 입력한 뒤 **이 숫자로 정정**을 누르세요. 정정은 즉시 반영되며 안내와 버튼은 관리 화면에서만 보입니다.

지도를 놓쳐 2~3클 차이가 생긴 경우에는 다음 지도에서 1클이 더 늘었고 두 지도 모두 중앙과 구석의 숫자가 일치할 때 자동으로 따라잡습니다. 새 도전을 시작해 숫자가 줄었다면 직접 확인해 주세요.

### 기록과 배치

**플레이 기록**에서는 맵 코드, 제목, 제작자, 날짜, 모드, 결과, 메모로 검색하고 열 제목을 눌러 정렬할 수 있습니다. 캡처 중에는 **새로고침**으로 최신 기록을 불러오세요. 클리어하지 않은 맵은 이전 기록을 이어가며 클리어한 맵을 다시 시작하면 새 회차로 기록합니다. 검색창 옆 **클리어**와 **어마챌** 필터를 함께 쓸 수 있습니다. 원하는 행을 선택하면 맵 코드를 복사하거나 해당 회차에 메모를 남길 수 있습니다. 메모는 입력칸을 벗어나거나 다른 기록을 선택하면 자동으로 저장됩니다. 창이 좁으면 제작자와 메모 열이 숨겨집니다. 맵 제목에 마우스를 올리면 두 값이 보입니다. **어마챌 그래프**에서는 날짜나 클리어 구간을 지정해 목숨 변화를 볼 수 있습니다.

**방송 글꼴**은 새 배치와 이전 버전의 배치 모두 **Noto Sans KR**로 시작합니다. **Pretendard**를 쓰려면 배치 편집 화면에서 선택하고 **방송에 적용**을 누르세요. 프리셋을 저장하면 선택한 글꼴도 함께 저장됩니다. 글꼴에 따라 제목이나 맵 코드의 너비가 달라질 수 있으니 미리보기에서 위치를 확인하세요. 관리 창의 글꼴은 계속 Pretendard입니다.

배치를 편집할 때는 왼쪽 메뉴가 접힙니다. 화면을 나가면 창 너비에 맞게 돌아옵니다.

- **요소 추가**에서 항목을 누르면 빈자리에 배치합니다. 이미 추가한 항목에는 개수가 표시됩니다. 작은 창에서는 아래쪽 **＋ 요소 추가**를 눌러 목록을 펼치세요.
- 체크무늬는 투명한 영역입니다. **HUD**를 켜면 목숨과 타이머 등이 표시될 자리를 대략 확인할 수 있습니다. 이 가이드는 방송에 나오지 않습니다. 요소를 끌거나 방향키로 1px씩 옮기세요. `Shift`를 누른 채 방향키를 누르면 10px씩 움직입니다.
- 오른쪽 **레이어** 목록의 맨 위 항목이 방송에서도 가장 앞에 보입니다. 항목을 끌거나 위아래 화살표로 순서를 바꾸세요.
- **글자에 맞춤**을 선택하면 상자 크기가 글자에 맞춰 바뀝니다. **오른쪽**을 선택하면 자릿수가 늘어날 때 오른쪽 끝을 기준으로 왼쪽으로 늘어납니다. **직접 지정**으로 너비와 높이를 고정한 뒤 **상자에 채우기**를 누르면 글자 크기를 한 번 맞춥니다.
- **실행 취소** 또는 `Ctrl+Z`로 최근 편집을 최대 50단계까지 되돌릴 수 있습니다. 한 번 끌어서 옮긴 동작은 한 단계입니다. 숫자를 입력하고 있을 때는 해당 입력칸에서만 실행을 취소합니다.
- 같은 이름으로 프리셋을 저장하면 **덮어쓰기** 전에 다시 확인합니다. 프리셋 파일에서 항목을 삭제했다면 6초 안에 삭제 안내의 **실행 취소**를 누르세요. 다음 편집을 시작하면 이 안내가 닫힙니다.

**방송에 적용**은 변경 사항이 있을 때만 켜집니다. 왼쪽 위 화살표로 돌아가면 방송에는 이전 배치가 유지됩니다. 창을 닫기 전에는 **배치 편집 계속**으로 이어서 작업할 수 있습니다. 등장과 퇴장 효과는 선택하면 바로 저장됩니다. **미리보기**는 트래커 안에서만 재생됩니다.

배치 편집 화면에서 자주 쓰는 구성을 프리셋으로 저장하면 **게임 정보**의 **배치 프리셋**에서 골라 **방송에 적용**할 수 있습니다. 플레이 기록과 설정은 기본적으로 실행 파일 옆의 `data` 폴더에 저장합니다. 처음 시험할 때는 별도 폴더에 압축을 풀어 기존 기록과 분리하세요.

## 맵 제목과 제작자 인식

맵 코드, 사망 횟수, 어마챌 목숨과 클리어 수는 내장 인식기로 읽습니다. **설정 → 맵 제목과 제작자 인식**에서 온라인 조회와 화면 인식을 설정할 수 있습니다.

**Wizul에서 맵 제목과 제작자 조회**는 처음 설치하거나 이 항목이 없는 구버전에서 업데이트하면 기본으로 켜집니다. 직접 꺼 둔 경우에는 다시 켜지지 않습니다. 설정을 바꾸면 다음 캡처부터 적용됩니다.

제목과 제작자를 확인하는 동안 관리 화면에는 ‘확인 중…’이 표시됩니다. 방송에서는 아직 확인하지 못한 항목을 비워 두고 조회와 화면 인식이 모두 끝나도 읽지 못한 항목에만 ‘미확인’을 표시합니다.

조회할 때 비공식 서비스인 `cdn.wizulus.com`에 확인한 맵 코드와 제작자 코드를 보냅니다. 화면이나 OBS 암호는 보내지 않습니다. 맵 정보에서 제목을 가져오고 제작자 프로필에서 이름을 확인합니다. 프로필을 읽지 못하면 맵 정보에 있는 이름을 씁니다. 이름을 바꾼 경우 게임 화면과 다를 수 있습니다.

온라인 조회를 끄거나 맵 조회에 실패하면 아래 도구로 화면을 읽습니다. 둘 다 설치하지 않아도 온라인 조회는 쓸 수 있습니다. 화면 인식 도구는 내장 인식기가 읽지 못한 맵 코드를 재확인할 때도 쓰입니다.

- Tesseract를 쓰려면 영어, 한국어, 일본어 데이터를 설치하세요. **설정 → 맵 제목과 제작자 인식**에서 실행 파일 경로와 언어를 확인하세요. 기본 경로는 `C:\Program Files\Tesseract-OCR\tesseract.exe`입니다.
- PaddleOCR를 쓰려면 아래와 같이 가상 환경을 만들고 인터프리터 경로를 등록하세요. 실행 파일 옆에 `ocr/python-path.txt`가 있으면 PaddleOCR를 우선 사용합니다. 모델을 처음 받을 때 인터넷 연결이 필요합니다.

```powershell
py -m venv work/venv
./work/venv/Scripts/python.exe -m pip install paddlepaddle==3.2.2 paddleocr==3.3.3 paddlex==3.3.13
(Resolve-Path ./work/venv/Scripts/python.exe).Path | Set-Content ./runtime-package/ocr/python-path.txt -Encoding utf8
```

## Windows x64 빌드

PowerShell 7과 .NET 9 SDK가 필요합니다. C++17을 지원하는 64비트 MinGW-w64의 `g++` 또는 Visual Studio의 x64 개발자 PowerShell에서 사용할 수 있는 `cl.exe`를 준비하세요. 저장소 최상위에서 실행합니다.

```powershell
./scripts/build-death-detector.ps1
dotnet publish ./src/Smm2ChallengeTracker.App/Smm2ChallengeTracker.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o runtime-package
./runtime-package/Smm2ChallengeTracker.App.exe
```

앱과 DLL을 같은 소스에서 빌드하세요. DLL과 라이선스 파일을 포함한 출력 폴더를 함께 사용합니다.

## 검사와 기여

앱을 닫은 뒤 게시용 빌드에서 다음 검사를 실행하세요. 검사 데이터는 `work` 아래에 분리되고 보고서는 `docs/verification`에 저장됩니다. Tesseract가 기본 경로에 없다면 `SMM2_TEST_TESSERACT` 환경 변수로 실행 파일을 지정할 수 있습니다. 외부 인식기가 없으면 해당 도구에 의존하는 일부 검사를 건너뜁니다.

```powershell
./scripts/verify-video-update.ps1 -Published
./scripts/verify-video-update.ps1 -Published -Ui
./scripts/verify-video-update.ps1 -Published -Smoke
./scripts/publish-verified-update.ps1
node ./scripts/verify-course-overlay.cjs
```

리플레이를 검사하려면 `work/video-replay`에 `0.jpg`, `0.5.jpg`, `1.jpeg`처럼 파일 이름에 초 단위 시각을 적은 이미지를 넣고 `./scripts/verify-video-update.ps1 -Published -Replay`를 실행하세요. 실제 시각순으로 읽으며 같은 시각의 이미지는 허용하지 않습니다. 리플레이는 저장한 이미지만 검사하므로 OBS의 응답 시간이나 캡처 누락은 따로 확인해야 합니다.

| 작업 | 주요 파일 |
| --- | --- |
| OBS 요청과 인식 순서 | [CourseTrackingService](src/Smm2ChallengeTracker.App/Services/CourseTrackingService.cs), [CaptureSession](src/Smm2ChallengeTracker.App/Services/CaptureSession.cs), [CaptureCadence](src/Smm2ChallengeTracker.App/Services/CaptureCadence.cs) |
| 지도 판독과 재확인 | [EndlessMapReader](src/Smm2ChallengeTracker.App/Services/EndlessMapReader.cs), [MapConfirmation](src/Smm2ChallengeTracker.App/Services/MapConfirmation.cs) |
| 사망과 재생 화면 구분 | [AttemptFilter](src/Smm2ChallengeTracker.App/Services/AttemptFilter.cs), [RetryCard](src/Smm2ChallengeTracker.App/Services/RetryCard.cs), [SwitchPlayback](src/Smm2ChallengeTracker.App/Services/SwitchPlayback.cs) |
| 맵과 기록 | [CourseVision](src/Smm2ChallengeTracker.App/Services/CourseVision.cs), [CourseTracker](src/Smm2ChallengeTracker.App/Services/CourseTracker.cs) |
| DLL 연동 | [C++ 코어](third-party/obs-smm2-deathcount), [HudDeathDetector](src/Smm2ChallengeTracker.App/Services/HudDeathDetector.cs) |
| 방송 화면과 배치 편집 | [Web](src/Smm2ChallengeTracker.App/Web), [배치 편집 화면](src/Smm2ChallengeTracker.App/CourseLayoutWindow.xaml), [편집 동작](src/Smm2ChallengeTracker.App/CourseLayoutWindow.cs) |
| 검사 | [CourseVerification](src/Smm2ChallengeTracker.App/Services/CourseVerification.cs), [VideoReplayVerification](src/Smm2ChallengeTracker.App/Services/VideoReplayVerification.cs) |

변경 사항과 재현 절차를 풀 리퀘스트에 적어 주세요. OBS 암호, 플레이 기록, 캡처 원본과 로컬 경로 파일은 커밋하지 마세요.

## 외부 구성 요소

- [obs-smm2-deathcount 0.2.0 기반 코드](third-party/obs-smm2-deathcount)에 [GPL v2](third-party/obs-smm2-deathcount/LICENSE)를 동봉했습니다.
- 방송 기본 글꼴은 Noto Sans KR입니다. [Noto Sans KR 라이선스](src/Smm2ChallengeTracker.App/Assets/NotoSansKR-OFL.txt)를 함께 제공합니다.
- 관리 창과 방송용 선택 글꼴로 [Pretendard 1.3.9](https://github.com/orioncactus/pretendard/releases/tag/v1.3.9)를 내장했습니다. [Pretendard 라이선스](src/Smm2ChallengeTracker.App/Assets/Pretendard-OFL.txt)를 함께 제공합니다.
- 게임 화면 인식용 이미지와 아이콘의 권리는 각 권리자에게 있습니다. 트래커 자체 코드에는 별도의 공개 배포 라이선스가 지정돼 있지 않습니다.
