using System.Globalization;

namespace Smm2ChallengeTracker.App;

// Resolve once at startup so XAML, background capture and OBS use the same language.
public static class Ui
{
    public static bool English { get; private set; }
    public static string Language => English ? "en" : "ko";

    internal static string Normalize(string? preference) => preference is "en" or "ko" ? preference : "system";

    internal static bool UseEnglish(string? preference, CultureInfo windowsLanguage) =>
        Normalize(preference) switch
        {
            "en" => true,
            "ko" => false,
            _ => windowsLanguage.TwoLetterISOLanguageName != "ko"
        };

    internal static void Initialize(string? preference) =>
        English = UseEnglish(preference, CultureInfo.CurrentUICulture);

    public static string LanguageLabel => English ? "Language" : "언어";
    public static string FollowWindows => English ? "Follow Windows" : "Windows 설정 따르기";
    public static string LanguageSaved => English
        ? "Language saved. Restart the tracker to apply it."
        : "언어 설정을 저장했습니다. 트래커를 다시 열면 적용됩니다.";
    public static string LanguageHint => English
        ? "Restart the tracker to change languages. OCR languages stay the same."
        : "트래커를 다시 열면 적용됩니다. 인식 언어는 바뀌지 않습니다.";

    public static string ClearsHeading => English ? "Clears" : "클리어";
    public static string Cleared => English ? "Cleared" : "클리어";
    public static string Exited => English ? "Left" : "나감";

    public static string BackToOverlay => English ? "Back to overlay settings" : "오버레이 설정으로 돌아가기";
    public static string BackHint => English
        ? "Return to overlay settings and keep your edits."
        : "오버레이 설정으로 돌아갑니다. 편집 중인 배치는 그대로 유지됩니다.";
    public static string EditLayout => English ? "Edit layout" : "배치 편집";
    public static string LayoutPresets => English ? "Layout presets" : "배치 프리셋";
    public static string PresetActions => English ? "Load, save or delete presets" : "프리셋 불러오기, 저장, 삭제";
    public static string Preset => English ? "Preset" : "프리셋";
    public static string NoneSelected => English ? "None" : "선택 안 함";
    public static string UndoEdit => English ? "Undo layout change" : "배치 편집 실행 취소";
    public static string UndoHint => English ? "Undo (Ctrl+Z)" : "실행 취소 (Ctrl+Z)";
    public static string Undo => English ? "Undo" : "실행 취소";
    public static string ShowHud => English ? "Show HUD guides" : "게임 HUD 가이드 표시";
    public static string HudHint => English
        ? "Show approximate positions for lives, coins, score and timer in the editor only."
        : "목숨, 코인, 점수와 타이머의 대략적인 위치를 표시합니다. 방송에는 보이지 않습니다.";
    public static string ApplyLayout => English ? "Apply to OBS" : "방송에 적용";
    public static string ResolutionHint => English
        ? "Use the same width and height for the OBS Browser source."
        : "OBS 브라우저 소스의 너비와 높이도 이 값에 맞추세요.";
    public static string Resolution => English ? "Resolution" : "해상도";
    public static string OverlayWidth => English ? "Overlay width" : "오버레이 너비";
    public static string OverlayHeight => English ? "Overlay height" : "오버레이 높이";
    public static string OverlayFont => English ? "Font" : "방송 글꼴";
    public static string FontHint => English
        ? "Apply the layout to use this font in OBS."
        : "이 배치의 방송 글꼴입니다. 배치를 적용하면 OBS에서도 바뀝니다.";
    public static string KeyboardHint => English
        ? "Arrow keys move 1 px. Hold Shift for 10 px. Ctrl+Z undoes an edit."
        : "방향키로 1px, Shift + 방향키로 10px씩 이동. Ctrl+Z로 실행 취소";
    public static string LayoutPreview => English ? "Overlay preview" : "방송 배치 미리보기";
    public static string LivesCoins => English ? "Lives / coins" : "목숨 / 코인";
    public static string ScoreTimer => English ? "Score / timer" : "점수 / 타이머";
    public static string OpenElements => English ? "＋ Add element" : "＋ 요소 추가";
    public static string ElementHint => English ? "Browse elements and preview their values." : "추가할 요소와 미리보기 값을 확인합니다.";
    public static string AddElement => English ? "Add element" : "요소 추가";
    public static string MoveUp => English ? "Move up" : "위로 이동";
    public static string MoveUpHint => English ? "Move up (closer to the front)" : "위로 이동 (방송에서 더 앞에 표시)";
    public static string MoveDown => English ? "Move down" : "아래로 이동";
    public static string MoveDownHint => English ? "Move down (closer to the back)" : "아래로 이동 (방송에서 더 뒤에 표시)";
    public static string DeleteElement => English ? "Delete selected element" : "선택한 요소 삭제";
    public static string DeleteHint => English ? "Delete selected element (Delete)" : "선택한 요소 삭제 (Delete)";
    public static string Layers => English ? "Layers" : "레이어";
    public static string LayersHint => English
        ? "The top layer appears in front. Drag a layer to reorder it."
        : "맨 위 레이어가 가장 앞에 보입니다. 항목을 끌어 순서를 바꿀 수 있습니다.";
    public static string Position => English ? "Position (px)" : "위치 (px)";
    public static string Horizontal => English ? "X" : "가로";
    public static string HorizontalHint => English ? "Horizontal position (px)" : "가로 위치 (px)";
    public static string Vertical => English ? "Y" : "세로";
    public static string VerticalHint => English ? "Vertical position (px)" : "세로 위치 (px)";
    public static string BoxSize => English ? "Box size (px)" : "상자 크기 (px)";
    public static string FitText => English ? "Fit text" : "글자에 맞춤";
    public static string FitTextHint => English
        ? "Resize the box automatically to fit the text."
        : "글자에 맞춰 상자 크기를 자동으로 조절합니다.";
    public static string Custom => English ? "Custom" : "직접 지정";
    public static string CustomHint => English ? "Set the width and height yourself." : "상자의 너비와 높이를 직접 입력합니다.";
    public static string Width => English ? "Width" : "너비";
    public static string WidthHint => English ? "Box width (px)" : "상자 너비 (px)";
    public static string Height => English ? "Height" : "높이";
    public static string HeightHint => English ? "Box height (px)" : "상자 높이 (px)";
    public static string Text => English ? "Text" : "글자";
    public static string PointSize => English ? "Size (pt)" : "크기 pt";
    public static string PointSizeHint => English ? "Font size (pt)" : "글자 크기 (pt)";
    public static string FillBox => English ? "Fill box" : "상자에 채우기";
    public static string FillBoxHint => English ? "Resize the text once to fit the box." : "상자 안에 들어가도록 글자 크기를 한 번 조절합니다.";
    public static string TopLeft => English ? "Top left" : "왼쪽 위";
    public static string Center => English ? "Center" : "가운데";
    public static string Right => English ? "Right" : "오른쪽";
    public static string RightHint => English
        ? "Align to the top right. The right edge stays fixed as the text changes."
        : "상자 오른쪽 위에 맞춥니다. 글자 수가 바뀌어도 오른쪽 끝이 고정됩니다.";
    public static string LayerOrder => English ? "Layer order" : "레이어 순서";
    public static string NoElements => English ? "No elements yet." : "아직 추가한 요소가 없습니다.";
    public static string SaveLayout => English ? "Save current layout" : "현재 배치 저장";
    public static string Save => English ? "Save" : "저장";
    public static string PresetName => English ? "Preset name" : "프리셋 이름";
    public static string PresetNameHint => English ? "Enter a preset name." : "프리셋 이름을 입력하세요.";

    public static string OpenCalendar => English ? "Open calendar" : "달력 열기";
    public static string EndlessGraph => English ? "Endless graph" : "어마챌 그래프";
    public static string GroupBy => English ? "View by" : "조회 기준";
    public static string Date => English ? "Date" : "날짜";
    public static string ClearRange => English ? "Clears" : "클리어 구간";
    public static string StartDate => English ? "Start date" : "시작일";
    public static string EndDate => English ? "End date" : "종료일";
    public static string MinClears => English ? "Minimum clears" : "최소 클리어 수";
    public static string MaxClearsHint => English
        ? "Leave blank to show all remaining clears."
        : "최대 클리어 수를 비우면 끝까지 표시합니다.";
    public static string MaxClears => English ? "Maximum clears" : "최대 클리어 수";
    public static string Show => English ? "Show" : "조회";

    public static string OpenSettings => English ? "Open settings" : "설정 열기";
    public static string Retry => English ? "Retry" : "다시 저장";
    public static string Game => English ? "Dashboard" : "게임 정보";
    public static string History => English ? "Play history" : "플레이 기록";
    public static string Overlay => English ? "Overlay" : "오버레이";
    public static string Settings => English ? "Settings" : "설정";
    public static string CopyCode => English ? "Copy course ID" : "맵 코드 복사";
    public static string PlayTime => English ? "Play time" : "플레이 시간";
    public static string Deaths => English ? "Deaths" : "사망 횟수";
    public static string Attempt => English ? "Run" : "회차";
    public static string Lives => English ? "Lives" : "목숨";
    public static string EnterCount => English ? "Enter count…" : "직접 입력…";
    public static string ShowAll => English ? "View all" : "전체 보기";
    public static string Recent => English ? "Recent runs" : "최근 플레이";
    public static string Course => English ? "Course" : "맵";
    public static string Result => English ? "Result" : "결과";
    public static string DeathCount => English ? "Deaths" : "사망";
    public static string NoRecent => English ? "Finished runs will appear here." : "플레이를 마친 맵이 여기에 쌓입니다.";
    public static string Capture => English ? "Capture" : "캡처";
    public static string PickPreset => English ? "Select a layout preset" : "배치 프리셋 선택";

    public static string ObsConnection => English ? "OBS connection" : "OBS 연결";
    public static string ObsHint => English
        ? "In OBS, open Tools → WebSocket Server Settings and enable the server."
        : "OBS의 도구 메뉴에서 WebSocket 서버 설정을 열어 서버를 켜세요.";
    public static string Address => English ? "Server address" : "서버 주소";
    public static string ObsAddress => English ? "OBS WebSocket server address" : "OBS WebSocket 서버 주소";
    public static string ObsPassword => English ? "OBS password" : "OBS 암호";
    public static string LoadSources => English ? "Load sources" : "소스 불러오기";
    public static string Remember => English ? "Remember on this PC" : "이 PC에 암호 기억";
    public static string RememberHint => English
        ? "Saved only for this Windows account. Leave unchecked on shared accounts."
        : "이 PC의 현재 Windows 계정에만 저장합니다. 공용 계정에서는 해제해 두세요.";
    public static string Forget => English ? "Forget password" : "저장한 암호 삭제";
    public static string ForgetHint => English
        ? "Remove the password saved for this address on this PC. Your OBS password stays the same."
        : "이 서버 주소에 저장한 암호를 이 PC에서 삭제합니다. OBS의 암호는 바뀌지 않습니다.";
    public static string GameVideo => English ? "Game capture" : "게임 화면";
    public static string SourceHint => English
        ? "Game source (16:9, without chat or alerts)"
        : "게임 화면 소스 (채팅과 후원이 없는 16:9 소스)";
    public static string ObsSource => English ? "OBS game source" : "OBS 게임 화면 소스";
    public static string Interval => English ? "Interval (seconds)" : "캡처 간격 (초)";
    public static string IntervalHint => English ? "Enter a value from 0.1 to 10 seconds." : "0.1초부터 10초까지 입력할 수 있습니다.";
    public static string ShortFades => English ? "Detect brief transitions" : "짧은 화면 전환 감지";
    public static string ShortFadesHint => English
        ? "Temporarily sample every 0.1 seconds to catch quick restarts and map screens. This can increase OBS load."
        : "빠른 재시작과 지도 화면을 놓치지 않도록 잠시 0.1초 간격으로 읽습니다. OBS 부하가 늘 수 있습니다.";
    public static string EndlessClears => English ? "Endless clears" : "어마챌 클리어 수";
    public static string CorrectCount => English ? "Corrected clear count" : "정정할 클리어 수";
    public static string CountHint => English ? "Enter a number from 0 to 999999." : "0에서 999999 사이의 숫자를 입력하세요.";
    public static string ApplyCount => English ? "Set count" : "이 숫자로 정정";
    public static string Immediate => English ? "Updates the overlay immediately." : "방송에 바로 반영됩니다.";
    public static string KeepCount => English ? "Keep current count" : "현재 값 유지";
    public static string KeepHint => English
        ? "Keep the count on stream and dismiss this message."
        : "방송에 표시된 값을 그대로 두고 안내를 닫습니다.";
    public static string UpdateHint => English ? "Use the count read from the map on stream." : "지도에서 읽은 숫자로 방송 표시를 바꿉니다.";

    public static string Changes => English ? "Lives and clears history" : "목숨과 클리어 수 변경 기록";
    public static string EndlessChanges => English ? "Endless history" : "어마챌 변경 기록";
    public static string LivesFormat => English ? "Lives {0}" : "목숨 {0}";
    public static string ClearsFormat => English ? "Clears {0}" : "클리어 {0}";
    public static string NameRecognition => English ? "Course titles and makers" : "맵 제목과 제작자 인식";
    public static string UseWizul => English ? "Look up course titles and makers on Wizul" : "Wizul에서 맵 제목과 제작자 조회";
    public static string WizulHint => English
        ? "Only course and maker IDs go to Wizul, an unofficial service. Changes take effect on the next capture."
        : "비공식 서비스인 Wizul에 맵 코드와 제작자 코드만 보냅니다. 설정을 바꾸면 다음 캡처부터 적용됩니다.";
    public static string FallbackHint => English
        ? "If lookup is off or the course cannot be found, the tracker uses PaddleOCR or Tesseract if configured."
        : "조회가 꺼져 있거나 맵을 찾지 못하면 설정된 PaddleOCR 또는 Tesseract로 화면을 읽습니다.";
    public static string Tesseract => English ? "Tesseract executable" : "Tesseract 실행 파일";
    public static string OcrLanguages => English ? "OCR languages" : "인식 언어";
    public static string OcrHint => English
        ? "Enter jpn+kor+eng to read Japanese, Korean and English."
        : "일본어, 한국어, 영어를 함께 읽으려면 jpn+kor+eng를 입력하세요.";
    public static string EditCourse => English ? "Edit current course details" : "현재 맵 정보 직접 수정";
    public static string EditHint => English
        ? "Stop capture first. Leave a field blank to keep its current value."
        : "캡처를 중지한 뒤 바꿀 항목만 입력하세요. 빈칸은 기존 내용을 유지합니다.";
    public static string Title => English ? "Course title" : "맵 제목";
    public static string NewTitle => English ? "Corrected course title" : "수정할 맵 제목";
    public static string Creator => English ? "Maker" : "제작자";
    public static string NewCreator => English ? "Corrected maker name" : "수정할 제작자";
    public static string SaveCourse => English ? "Save details" : "맵 정보 저장";
    public static string ImageTest => English ? "Test with an image" : "이미지 파일로 테스트";
    public static string ImageHint => English
        ? "The tracker reads this image repeatedly. Switch back to OBS before going live."
        : "선택한 이미지를 반복해서 읽습니다. 방송 전에 OBS 소스로 전환하세요.";
    public static string UseObs => English ? "Switch to OBS" : "OBS 소스로 전환";
    public static string ChooseImage => English ? "Choose image" : "이미지 선택";
    public static string ImagePath => English ? "Test image path" : "테스트 이미지 경로";
    public static string BrowserSource => English ? "OBS Browser source" : "OBS 브라우저 소스";
    public static string BrowserHint => English
        ? "Add a Browser source in OBS. Use the URL and dimensions below."
        : "브라우저 소스를 추가하고 아래 주소와 해상도를 그대로 입력하세요.";
    public static string Url => English ? "URL" : "주소";
    public static string CopyUrl => English ? "Copy URL" : "주소 복사";
    public static string CombinedUrl => English ? "Combined overlay URL" : "통합 오버레이 주소";
    public static string Effects => English ? "Entry and exit effects" : "등장과 퇴장 효과";
    public static string EffectHint => English
        ? "Elements enter and leave from the selected side. Restarting the same course keeps them on screen."
        : "고른 방향에서 들어오고 같은 방향으로 나갑니다. 같은 맵을 다시 시작할 때는 화면에 그대로 남습니다.";

    public static string Refresh => English ? "Refresh" : "새로고침";
    public static string Endless => English ? "Endless" : "어마챌";
    public static string EndlessFilter => English
        ? "Show only courses played in Endless Challenge."
        : "어마챌에서 플레이한 맵만 표시합니다.";
    public static string ClearedFilter => English ? "Show only cleared courses." : "클리어한 맵만 표시합니다.";
    public static string Search => English ? "Search history" : "플레이 기록 검색";
    public static string SearchHint => English
        ? "Search by course ID, title, maker, date, mode, result or note."
        : "맵 코드, 제목, 제작자, 날짜, 모드, 결과 또는 메모로 검색하세요.";
    public static string SearchPlaceholder => English ? "Search by ID, title, maker or note" : "맵 코드, 제목, 제작자, 메모 검색";
    public static string Code => English ? "Course ID" : "맵 코드";
    public static string Mode => English ? "Mode" : "모드";
    public static string Started => English ? "Started" : "시작 일시";
    public static string Note => English ? "Note" : "메모";
    public static string NoHistory => English ? "No matching runs." : "표시할 플레이 기록이 없습니다.";
    public static string Next => English ? "Next" : "다음";
    public static string Previous => English ? "Previous" : "이전";
    public static string PlayNote => English ? "Run note" : "플레이 메모";
    public static string NoteHint => English ? "Notes save automatically when you finish editing." : "입력을 마치면 자동으로 저장합니다.";

    public static string StartupError => English ? "SMM2 Tracker startup error" : "SMM2 Tracker 시작 오류";
    public static string CurrentPreview => English ? "Current game preview" : "현재 게임 미리보기";
    public static string SamplePreview => English ? "Sample preview" : "예시 미리보기";
    public static string PreviewHint => English
        ? "Values are from when you opened the editor. Samples fill empty fields."
        : "편집기를 열 때의 값입니다. 비어 있는 항목에는 예시가 표시됩니다.";
    public static string GamePreview => English ? "Game preview" : "게임 미리보기";
    public static string CloseElements => English ? "Close elements" : "요소 목록 닫기";
    public static string ImagePrefix => English ? "Image " : "이미지 ";
    public static string ImageMode => English ? "Image test" : "이미지 테스트";
    public static string WarningHint => English
        ? "Appears on stream only if the server, video connection or capture fails."
        : "서버나 영상 연결에 문제가 있거나 캡처 오류가 생길 때만 방송에 표시합니다.";
    public static string ResolutionNumber => English ? "Enter whole numbers for the resolution." : "해상도에는 정수를 입력하세요.";
    public static string ResolutionRange => English
        ? "Use a resolution from 320×180 to 7680×4320."
        : "해상도는 320×180부터 7680×4320까지 설정할 수 있습니다.";
    public static string LimitReached => English ? "You can add up to 30 elements." : "요소는 최대 30개까지 추가할 수 있습니다.";
    public static string NoRoom => English
        ? "No free space. Move or resize the new element to avoid overlap."
        : "빈자리가 부족해 다른 요소 위에 추가했습니다. 위치나 크기를 조절하세요.";
    public static string InvalidPosition => English ? "Enter numbers for position and size." : "위치와 크기에 숫자를 입력하세요.";
    public static string InvalidBox => English
        ? "Keep the box on the canvas and set the font size to 1–600 pt."
        : "상자를 화면 안에 배치하고 글자 크기를 1~600pt로 입력하세요.";
    public static string Unapplied => English ? "Not applied to OBS" : "아직 방송에 반영되지 않음";
    public static string Unchanged => English ? "No changes" : "변경 사항 없음";
    public static string DiscardLayout => English
        ? "Your changes have not been applied to OBS. Discard them and leave?"
        : "방송에 적용하지 않은 변경 사항이 있습니다. 변경 사항을 버리고 나갈까요?";

    public static string UndoPreset => English ? "Undo preset deletion (Ctrl+Z)" : "프리셋 삭제 취소 (Ctrl+Z)";
    public static string ApplyFailed => English ? "Could not apply the layout. " : "배치를 적용하지 못했습니다. ";
    public static string HistoryFile => English ? "The history file" : "기록 파일";
    public static string PresetReadFailed => English ? "Could not read the preset file." : "프리셋 파일을 읽지 못했습니다.";
    public static string PresetSaveFailed => English ? "Could not save the preset.\n" : "프리셋을 저장하지 못했습니다.\n";
    public static string PresetFile => English ? "The preset file" : "프리셋 파일";
    public static string Overwrite => English ? "Overwrite" : "덮어쓰기";
    public static string OverwriteHint => English
        ? "Confirm to replace the saved preset. Your live layout stays the same."
        : "확인 후 같은 이름의 프리셋을 바꿉니다. 방송 배치는 바뀌지 않습니다.";
    public static string SaveHint => English
        ? "Save as a new preset. Your live layout stays the same."
        : "새 프리셋으로 저장합니다. 방송 배치는 바뀌지 않습니다.";
    public static string PresetInvalid => English
        ? "Could not read the preset file. Check its format."
        : "프리셋 파일을 읽지 못했습니다. 파일 형식을 확인해 주세요.";
    public static string NoPresets => English ? "No saved presets." : "저장한 프리셋이 없습니다.";
    public static string DeletePreset => English ? "Delete preset" : "프리셋 삭제";
    public static string OnAir => English ? "Applied" : "적용 중";
    public static string Editing => English ? "Editing" : "편집 중";
    public static string PresetNameLength => English
        ? "Enter a preset name between 1 and 64 characters."
        : "프리셋 이름을 1~64자로 입력하세요.";
    public static string PresetMissing => English ? "Preset not found." : "프리셋을 찾지 못했습니다.";
    public static string PresetExists => English ? "A preset with that name already exists." : "같은 이름의 프리셋이 있습니다.";
    public static string InvalidElement => English ? "Unsupported element." : "지원하지 않는 요소입니다.";
    public static string TitlePending => English ? "Checking title…" : "제목 확인 중…";
    public static string TitleUnknown => English ? "Title unavailable" : "제목 미확인";
    public static string MakerPending => English ? "Checking maker…" : "제작자 확인 중…";
    public static string MakerUnknown => English ? "Maker unavailable" : "제작자 미확인";
    public static string Normal => English ? "Normal" : "일반";
    public static string WaitingMode => English ? "Normal / waiting" : "일반 / 맵 대기";

    public static string InvalidRange => English ? "Check the clear range." : "클리어 구간을 확인하세요.";
    public static string InvalidDates => English ? "The end date is before the start date." : "종료일이 시작일보다 빠릅니다.";
    public static string NoLives => English ? "No lives recorded in this range." : "선택한 범위에 목숨 기록이 없습니다.";
    public static string LivesSamples => English ? "Samples" : "목숨 기록";
    public static string Low => English ? "Low" : "최저";
    public static string High => English ? "High" : "최고";
    public static string Last => English ? "Last" : "마지막";
    public static string Change => English ? "Change" : "변화";
    public static string Boundary => English ? "Lives carried over from the previous entry" : "앞선 기록에서 이어진 목숨";
    public static string UnknownClears => English ? "Clears unknown" : "클리어 미확인";

    public static string PresetInfo => English
        ? "Save a layout as a preset in the layout editor."
        : "배치 편집에서 자주 쓰는 배치를 프리셋으로 저장할 수 있습니다.";
    public static string UnsavedLayout => English
        ? "The live layout does not match any saved preset."
        : "지금 방송에는 프리셋으로 저장하지 않은 배치가 나갑니다.";
    public static string Applied => English ? "Layout applied to OBS." : "배치를 방송에 적용했습니다.";
    public static string InvalidSettings => English
        ? "Could not read OBS settings. Check the values."
        : "OBS 설정 파일을 읽지 못했습니다. 입력값을 확인하세요.";
    public static string HistoryFailed => English ? "Could not save history. " : "기록을 저장하지 못했습니다. ";
    public static string DiscardChanges => English
        ? "\n\nDiscard unsaved changes and close?"
        : "\n\n저장하지 못한 변경 사항을 버리고 닫을까요?";
    public static string SaveFailed => English ? "Save failed" : "저장 실패";
    public static string ContinueLayout => English ? "Resume editing" : "배치 편집 계속";
    public static string StopCapture => English ? "Stop capture" : "캡처 중지";
    public static string SavedNext => English
        ? "Settings saved. Changes apply next time you start capture."
        : "설정을 저장했습니다. 다음 캡처부터 적용됩니다.";
    public static string Saved => English ? "Settings saved." : "설정을 저장했습니다.";
    public static string SettingsFile => English ? "The settings file" : "설정 파일";
    public static string SettingsFailed => English ? "Could not save settings. " : "설정을 저장하지 못했습니다. ";
    public static string DiskFull => English
        ? "Free up some disk space and try saving again."
        : "저장 공간이 부족합니다. 공간을 확보한 뒤 다시 저장해 주세요.";
    public static string MissingFolder => English ? "Check that the save folder exists." : "저장 폴더가 있는지 확인해 주세요.";
    public static string GoToField => English ? "Go to field" : "입력칸으로 이동";
    public static string RetryNote => English ? "Retry note" : "메모 다시 저장";
    public static string CopiedCode => English ? "Course ID copied." : "맵 코드를 복사했습니다.";
    public static string CopiedUrl => English ? "Overlay URL copied." : "오버레이 주소를 복사했습니다.";
    public static string ClipboardError => English
        ? "Clipboard unavailable. Try copying again shortly."
        : "클립보드를 사용할 수 없습니다. 잠시 후 다시 복사해 주세요.";
    public static string EffectSuffix => English ? " effect" : " 효과";
    public static string Left => English ? "Left" : "왼쪽";
    public static string Up => English ? "Up" : "위쪽";
    public static string Down => English ? "Down" : "아래쪽";
    public static string Fade => English ? "Fade" : "서서히 나타나고 사라지기";
    public static string NoEffect => English ? "None" : "효과 없음";
    public static string EffectFailed => English ? "Could not save the effect. " : "효과를 저장하지 못했습니다. ";
    public static string Preview => English ? "Preview" : "미리보기";
    public static string SampleDeaths => English ? "3 deaths" : "3회";
    public static string SampleTitle => English ? "A Walk in the Clouds" : "구름 위의 산책";
    public static string SampleMaker => English ? "SkyStar" : "하늘별";

    public static string LoadingSources => English ? "Loading sources from OBS…" : "OBS에서 소스 목록을 불러오는 중입니다…";
    public static string SelectSource => English
        ? "Sources loaded. Select the game capture source."
        : "소스를 불러왔습니다. 캡처보드 소스를 선택하세요.";
    public static string NoSources => English
        ? "No sources found. Add a Video Capture Device in OBS."
        : "불러올 소스가 없습니다. OBS에 비디오 캡처 장치를 추가하세요.";
    public static string SourceFailed => English
        ? "Could not load OBS sources. Check the connection and try again."
        : "OBS에서 소스 목록을 불러오지 못했습니다. 연결 상태를 확인하고 다시 시도해 주세요.";
    public static string InvalidInterval => English
        ? "Enter a capture interval from 0.1 to 10 seconds."
        : "캡처 간격은 0.1~10초로 입력하세요.";
    public static string StartCapture => English ? "Start capture" : "캡처 시작";
    public static string Start => English ? "Start" : "시작";
    public static string Stop => English ? "Stop" : "중지";
    public static string Wait => English ? "Wait" : "잠시만";
    public static string Stopping => English ? "Stopping" : "중지하는 중";
    public static string Starting => English ? "Starting" : "시작하는 중";
    public static string Capturing => English ? "● Capturing" : "● 캡처 중";
    public static string Idle => English ? "○ Idle" : "○ 캡처 대기";
    public static string Connected => English ? "OBS connected" : "OBS 연결됨";
    public static string WaitingObs => English ? "Waiting for OBS" : "OBS 연결 대기";
    public static string Busy => English ? "Busy" : "처리 중";
    public static string CompactActive => English ? "●\nActive" : "●\n캡처 중";
    public static string CompactIdle => English ? "○\nIdle" : "○\n대기";
    public static string StopBeforeLoad => English ? "Stop capture before loading sources." : "캡처를 중지한 뒤 소스 목록을 불러오세요.";
    public static string StoppedSaved => English ? "Capture stopped and history saved." : "캡처를 중지하고 기록을 저장했습니다.";
    public static string NeedLanguages => English ? "Enter the OCR languages in Settings." : "설정에서 맵 정보를 읽을 언어를 입력하세요.";
    public static string NeedSource => English ? "Select the game source." : "게임 화면 소스를 선택하세요.";
    public static string NeedSources => English
        ? "Click Load sources and select the game source."
        : "소스 불러오기를 누른 뒤 게임 화면 소스를 선택하세요.";
    public static string Connecting => English ? "Connecting to OBS…" : "OBS에 연결하는 중입니다…";
    public static string IdsOnly => English
        ? "Reading only course IDs and numbers. Enable Wizul or configure OCR in Settings for titles and makers."
        : "맵 코드와 숫자만 읽습니다. 제목과 제작자도 표시하려면 설정에서 Wizul 조회나 글자 인식을 켜세요.";
    public static string InvalidCount => English
        ? "Enter a clear count from 0 to 999999."
        : "클리어 수는 0에서 999999 사이로 입력하세요.";
    public static string MapChanged => English
        ? "The map count changed. Check the new value."
        : "지도 숫자가 바뀌었습니다. 새 값을 확인해 주세요.";
    public static string CountKept => English ? "Keeping the current count on stream." : "방송에 표시된 클리어 수를 유지합니다.";
    public static string ImageFilter => English ? "Images|*.png;*.jpg;*.jpeg;*.bmp" : "이미지|*.png;*.jpg;*.jpeg;*.bmp";
    public static string NoRun => English ? "No course record to edit." : "수정할 맵 기록이 없습니다.";
    public static string CourseSaved => English ? "Course details saved." : "맵 정보를 저장했습니다.";
    public static string Combined => English ? "Combined overlay" : "통합 오버레이";
    public static string Unknown => English ? "Unknown" : "미확인";
    public static string EndlessActive => English ? "Endless active" : "어마챌 진행 중";
    public static string EndlessIdle => English ? "Endless idle" : "어마챌 대기 중";
    public static string AwaitMap => English ? ". Waiting for the next map." : ". 다음 지도를 기다리는 중입니다.";
    public static string AwaitCourse => English ? "Waiting for a course" : "맵 시작 대기";
    public static string UnknownId => English ? "ID unavailable" : "맵 코드 미확인";
    public static string Pending => English ? "Checking…" : "확인 중…";
    public static string CreatorPrefix => English ? "Maker · " : "제작자 ";
    public static string DashboardHint => English
        ? "The course ID and stats appear when the course starts."
        : "맵 시작 화면이 나오면 코드와 기록이 표시됩니다.";
    public static string Stopped => English ? "Capture stopped" : "캡처 중지됨";
    public static string StoppedStatus => English ? "■ Capture stopped" : "■ 캡처 중지됨";
    public static string CompactStopped => English ? "■\nOff" : "■\n중지됨";
    public static string Playing => English ? "Playing" : "플레이 중";
    public static string ImageWarning => English
        ? "Image test mode. Switch to an OBS source in Settings before streaming."
        : "이미지 테스트 모드입니다. 방송 전에 설정에서 OBS 소스로 전환하세요.";
    public static string SourcePrompt => English
        ? "Select your OBS game source in Settings."
        : "설정에서 OBS 게임 화면 소스를 선택하세요.";
    public static string CaptureError => English ? "⚠ Capture error" : "⚠ 캡처 오류";
    public static string Error => English ? "Error" : "오류";
    public static string RestartCapture => English ? "\nRestart capture" : "\n캡처 다시 시작";
    public static string Checking => English ? "Checking screen" : "화면 확인 중";
    public static string CourseStart => English ? "Course start" : "맵 시작";
    public static string Restart => English ? "Restart" : "다시 시작";
    public static string PlayAgain => English ? "Play again" : "같은 맵 다시 플레이";
    public static string ExitCourse => English ? "Exit course" : "맵 나가기";
    public static string EndlessMap => English ? "Endless map" : "어마챌 지도";
    public static string DeathMarker => English ? "Death marker" : "사망 표시";
    public static string MainMenu => English ? "Main menu" : "메인 메뉴";
    public static string EndlessLobby => English ? "Endless lobby" : "어마챌 대기 화면";
    public static string Suspend => English ? "Endless suspended" : "어마챌 중단";
    public static string Paused => English ? "Paused" : "일시 정지";
    public static string Transition => English ? "Transition" : "화면 전환 중";

    public static string ChangePassword => English ? "Update password" : "저장한 암호 변경";
    public static string ChangeHint => English
        ? "Check to update after the next successful connection."
        : "체크하면 다음 연결에 성공했을 때 바뀝니다.";
    public static string UsingPassword => English ? "Using the password saved for this address." : "이 주소에 저장한 암호를 사용합니다.";
    public static string PasswordHint => English
        ? "Save in Windows Credential Manager after OBS authentication."
        : "체크하면 OBS 인증 후 Windows 자격 증명 관리자에 저장합니다.";
    public static string EnterPassword => English
        ? "Could not read the saved password. Enter it manually."
        : "저장한 암호를 읽지 못했습니다. 암호를 직접 입력하세요.";
    public static string PasswordDeleted => English
        ? "Removed the saved password for this address."
        : "이 주소에 저장한 암호를 삭제했습니다.";
    public static string ForgetFailed => English
        ? "Could not remove the password. Check Windows Credential Manager."
        : "암호를 삭제하지 못했습니다. Windows 자격 증명 관리자를 확인하세요.";
    public static string PasswordAddress => English
        ? "Check the OBS server address before saving the password."
        : "암호를 기억하려면 OBS 서버 주소를 확인하세요.";
    public static string PasswordRequired => English
        ? "Enter a password or uncheck the option to remember it."
        : "기억할 암호를 입력하거나 암호 기억을 해제하세요.";
    public static string PasswordSkipped => English
        ? "OBS did not request a password. Nothing was saved."
        : "OBS에서 암호를 요청하지 않아 저장하지 않았습니다.";
    public static string PasswordFailed => English
        ? "Connected to OBS but could not save the password."
        : "OBS에 연결했습니다. 암호는 저장하지 못했습니다.";
    public static string ObsFailed => English
        ? "Could not connect. Check that OBS and its WebSocket server are running. Verify the address and port."
        : "OBS에 연결하지 못했습니다. OBS와 WebSocket 서버가 켜져 있는지, 주소와 포트가 맞는지 확인해 주세요.";
    public static string ObsResponse => English
        ? "Could not read the OBS response. Check the WebSocket server address and port."
        : "OBS 응답을 읽지 못했습니다. WebSocket 서버 주소와 포트를 확인해 주세요.";

    public static string Suspended => English ? "Paused" : "중단";
    public static string OtherCourse => English ? "New course" : "다른 맵 시작";
    public static string MapMove => English ? "Next Endless course" : "어마챌 맵 이동";
    public static string Moved => English ? "Moved" : "맵 이동";
    public static string CourseExit => English ? "Left course" : "맵 나감";
    public static string Excluded => English ? "Unknown course. Clear excluded." : "맵 미확인으로 클리어 집계 제외";
    public static string Incomplete => English ? "Open" : "미완료";
    public static string Initial => English ? "Initial" : "초기값";
    public static string Status => English ? "Status" : "현재 상태";
    public static string SampleAttempt => English ? "Run 1" : "1회차";
    public static string Warning => English ? "Alert" : "오류 안내";
    public static string CheckVideo => English ? "Check video connection" : "영상 연결 확인";
    public static string Source => English ? "Video source" : "영상 소스";
    public static string CaptureCard => English ? "Capture card" : "캡처보드";

    public static string ChooseRun => English ? "Select a run with a course ID." : "맵 코드가 있는 기록을 선택하세요.";
    public static string ChooseNote => English
        ? "Select a run to add a note. Notes save automatically."
        : "기록을 선택하면 해당 맵에 메모를 남길 수 있습니다. 메모는 자동으로 저장됩니다.";
    public static string NoCode => English ? "No course ID" : "맵 코드 없음";
    public static string NoteSaved => English ? "Note saved." : "메모를 저장했습니다.";
    public static string NoteFailure => English ? "Could not save the note. " : "메모를 저장하지 못했습니다. ";
    public static string NoteFailed => English ? "Could not save the note." : "메모를 저장하지 못했습니다.";

    public static string ReadFailed => English ? "Could not read course details." : "맵 정보를 읽을 수 없습니다.";
    public static string WaitingCapture => English ? "Waiting for capture" : "캡처 대기";
    public static string Manual => English ? "Manual" : "수동";
    public static string LifeLost => English ? "Death −1 (awaiting confirmation)" : "사망 -1 (화면 확인 대기)";
    public static string MapUnreadable => English
        ? "Could not verify the count. Will check the next map."
        : "클리어 수를 확인하지 못했습니다. 다음 지도에서 다시 확인합니다.";
    public static string MapConflict => English
        ? "Map readings disagree. Keeping the current count."
        : "지도에서 읽은 숫자가 서로 달라 기존 값을 유지합니다.";
    public static string MapUnclear => English
        ? "Could not read the map. Keeping the current count."
        : "지도 숫자를 읽을 수 없어 기존 값을 유지합니다.";
    public static string ConsecutiveMaps => English ? "Consecutive maps" : "연속 지도 확인";
    public static string VerifiedMap => English ? "Endless map" : "어마챌 지도 확인";
    public static string NumberRange => English ? "Enter a number from 0 to 999999." : "0~999999 사이로 입력하세요.";
    public static string ChooseCourse => English ? "Selecting an Endless course" : "어마챌 맵 선택";
    public static string CourseCleared => English ? "Course clear!" : "맵 클리어!";
    public static string PauseMenu => English ? "Pause menu" : "일시 정지 메뉴";
    public static string CheckingCourse => English ? "Checking course details" : "맵 정보 확인 중";
    public static string StartScreen => English ? "Start screen" : "시작 화면 확인";
    public static string Resumed => English ? "Capture resumed" : "캡처 재개";
    public static string Waiting => English ? "Idle" : "대기";

    public static string EmptyHistory => English ? "Play history is empty." : "플레이 기록이 비어 있습니다.";
    public static string ReadingCourse => English ? "Reading course details" : "맵 정보 읽는 중";
    public static string ChooseObs => English
        ? "Connect to OBS and select the game capture source."
        : "OBS 연결 후 캡처보드 소스를 선택하세요.";
    public static string DeathLag => English
        ? "Capture stopped because death detection fell behind. Increase the capture interval in Settings."
        : "사망 판정이 늦어져 캡처를 중지했습니다. 설정에서 캡처 간격을 늘려 주세요.";
    public static string MapLag => English
        ? "Capture stopped because map recognition fell behind. Increase the capture interval in Settings."
        : "지도를 읽는 데 시간이 걸려 캡처를 중지했습니다. 설정에서 캡처 간격을 늘려 주세요.";
    public static string Album => English ? "Switch Album" : "스위치 앨범";
    public static string RetryCard => English ? "Retry screen" : "재도전 카드";
    public static string CaptureLag => English
        ? "Capture stopped because processing fell behind. Increase the capture interval or check OCR settings."
        : "화면 처리가 늦어져 캡처를 중지했습니다. 캡처 간격을 늘리거나 글자 인식 설정을 확인하세요.";
    public static string VideoRequired => English ? "Check video connection" : "영상 연결 확인 필요";
    public static string NameTimeout => English
        ? "Course lookup timed out. Only the course ID was saved."
        : "맵 정보 확인이 늦어져 맵 코드만 기록했습니다.";
    public static string MapAndLobby => English ? "Map and lobby" : "지도와 대기 화면 확인";
    public static string CodeTimeout => English
        ? "Course ID recognition timed out. Will retry at the next course start."
        : "맵 코드 인식 시간이 초과됐습니다. 다음 시작 화면에서 다시 확인합니다.";
    public static string LivesRetry => English ? "Will check lives again on the next screen." : "목숨 수는 다음 화면에서 다시 확인합니다.";
    public static string CheckWizul => English
        ? "Course ID saved. Check Wizul connectivity and OCR settings."
        : "맵 코드는 기록했습니다. Wizul 연결과 글자 인식 설정을 확인하세요.";
    public static string CheckOcr => English
        ? "Course ID saved. Check title and maker recognition settings."
        : "맵 코드는 기록했습니다. 제목과 제작자 인식 설정을 확인하세요.";
    public static string RetryDetails => English
        ? "Could not save course details. Will retry on the next save."
        : "맵 정보를 저장하지 못했습니다. 다음 저장 때 다시 시도합니다.";
    public static string BadDirection => English ? "Unsupported overlay or direction." : "지원하지 않는 오버레이 또는 이동 방향입니다.";
    public static string InvalidFont => English
        ? "Enter 0 for automatic sizing or a font size of 1–600 pt."
        : "글자 크기는 0(자동) 또는 1~600pt로 입력하세요.";
    public static string InvalidLayout => English
        ? "Keep up to 30 elements on the canvas and set font sizes to 1–600 pt."
        : "요소는 화면 안에 최대 30개까지 배치하고 글자 크기는 1~600pt로 설정하세요.";
    public static string StopToEdit => English ? "Stop capture before editing." : "캡처를 중지한 뒤 수정해 주세요.";
    public static string ReadIdFirst => English
        ? "No course to edit. Read an ID from a course start screen first."
        : "수정할 맵이 없습니다. 맵 시작 화면에서 코드를 먼저 읽어야 합니다.";
    public static string ImmutableId => English ? "The course ID cannot be changed." : "맵 코드는 변경할 수 없습니다.";
    public static string NeedDetails => English
        ? "Enter a course title or maker name to update."
        : "수정할 맵 제목이나 제작자 이름을 입력하세요.";

    public static string MissingReference => English ? "Missing reference image — " : "기준 이미지가 없습니다: ";
    public static string CodeFailed => English
        ? "Could not read the course ID. Check the capture and OCR settings."
        : "맵 코드를 읽지 못했습니다. 캡처 화면과 글자 인식 설정을 확인하세요.";
    public static string RetryCode => English ? "Could not read the course ID. Retrying." : "맵 코드를 읽지 못해 다시 확인하고 있습니다.";
    public static string TesseractFailed => English ? "Could not start Tesseract." : "Tesseract를 시작하지 못했습니다.";
    public static string CheckModels => English ? "Check OCR language models and paths. " : "OCR 언어 모델과 경로를 확인하세요. ";
    public static string DetectorFailed => English ? "Could not start the death detector." : "사망 감지기를 시작하지 못했습니다.";
    public static string FrameFailed => English
        ? "Could not process the death detection frame."
        : "사망 감지 프레임을 처리하지 못했습니다.";

    public static string AddressExample => English
        ? "Enter an OBS address such as ws://127.0.0.1:4455."
        : "OBS 주소는 ws://127.0.0.1:4455 형식으로 입력하세요.";
    public static string AddressOptions => English
        ? "Remove credentials and extra options from the address. Enter the password separately."
        : "서버 주소에서 로그인 정보와 추가 옵션을 빼고 암호는 암호 칸에 입력하세요.";
    public static string ServerFailed => English
        ? "Unexpected OBS response. Check the address and WebSocket settings."
        : "OBS 서버 응답을 확인할 수 없습니다. 서버 주소와 WebSocket 설정을 확인하세요.";
    public static string LoginFailed => English
        ? "Could not sign in to OBS. Check the password in WebSocket Server Settings."
        : "OBS에 로그인하지 못했습니다. WebSocket 서버 설정에서 암호를 확인하세요.";
    public static string RequestFailed => English ? "OBS request failed" : "OBS 요청 실패";
    public static string Disconnected => English ? "OBS is not connected." : "OBS가 연결되지 않았습니다.";
    public static string LostConnection => English
        ? "Lost the OBS connection. Check WebSocket settings and password."
        : "OBS 연결이 끊겼습니다. WebSocket 서버 설정과 암호를 확인하세요.";
    public static string ImageTooLarge => English ? "The OBS image response is too large." : "OBS 이미지 응답이 너무 큽니다.";
    public static string MissingIcon => English ? "Death icon not found." : "사망 아이콘이 없습니다.";
    public static string MissingFont => English ? "Overlay font not found." : "오버레이 글꼴이 없습니다.";
    public static string ImageDecodeFailed => English ? "Could not read the image." : "이미지를 읽지 못했습니다.";
    public static string PaddleFailed => English ? "Could not start PaddleOCR." : "PaddleOCR를 시작할 수 없습니다.";
    public static string PaddleStopped => English ? "PaddleOCR stopped." : "PaddleOCR가 종료됐습니다.";
    public static string CredentialFailed => English ? "Could not read the saved password." : "저장한 암호를 읽지 못했습니다.";
    public static string InvalidPassword => English ? "Unsupported password format." : "저장할 수 없는 형식의 암호입니다.";

    // Only translate tracker-defined codes. Course names, maker names, notes and OBS sources
    // are user content, even if their text happens to match one of these values.
    internal static string ModeName(string? mode) => mode switch
    {
        "일반" => Normal,
        "어마챌" => Endless,
        "미확인" => Unknown,
        _ => mode ?? ""
    };

    internal static string ActivityName(string activity) => activity switch
    {
        "캡처 대기" => WaitingCapture,
        "사망" => English ? "Death" : activity,
        "메인 메뉴" => MainMenu,
        "어마챌 맵 이동" => MapMove,
        "어마챌 맵 선택" => ChooseCourse,
        "어마챌 중단" => Suspend,
        "맵 나감" => CourseExit,
        "맵 미확인으로 클리어 집계 제외" => Excluded,
        "맵 클리어!" => CourseCleared,
        "일시 정지 메뉴" => PauseMenu,
        "플레이 중" => Playing,
        "맵 정보 확인 중" => CheckingCourse,
        "다른 맵 시작" => OtherCourse,
        "맵 시작" => CourseStart,
        "캡처 중지" => StopCapture,
        "영상 연결 확인 필요" => VideoRequired,
        "캡처 재개" => Resumed,
        _ => activity
    };

    internal static string CountSource(string? source) => source switch
    {
        "초기값" => Initial,
        "미확인" => Unknown,
        "수동" => Manual,
        "사망 -1 (화면 확인 대기)" => LifeLost,
        "연속 지도 확인" => ConsecutiveMaps,
        "어마챌 지도 확인" => VerifiedMap,
        "시작 화면 확인" => StartScreen,
        "지도와 대기 화면 확인" => MapAndLobby,
        "클리어 +1 (화면 확인 대기)" when English => "Clear +1 (awaiting confirmation)",
        "클리어 후 화면 OCR" when English => "Post-clear OCR",
        _ => source ?? ""
    };

    internal static string ClearNumber(string value) => English ? value : value + "클";

    internal static string Clears(string value) => English
        ? value + (value == "1" ? " clear" : " clears")
        : value + "클";

    internal static string RunNumber(string value) => English ? $"Run {value}" : $"{value}회차";
    internal static string Add(string name) => English ? $"Add {name}" : $"{name} 추가";
    internal static string Placed(int count) => English ? $"Placed × {count}" : $"배치한 요소 {count}개";
    internal static string RemovePreset(string name) => English ? $"Delete preset {name}" : $"{name} 프리셋 삭제";
    internal static string Load(string name) => English ? $"Load {name}" : $"{name} 불러오기";
    internal static string LoadPreset(string name) => English ? $"Load preset {name}" : $"{name} 프리셋 불러오기";
    internal static string SavedEffect(string label) => English ? $"Saved effect for {label}." : $"{label} 효과를 저장했습니다.";
    internal static string PreviewEffect(string label) => English ? $"Preview effect for {label}" : $"{label} 효과 미리보기";
    internal static string Keep(string count) => English ? $"Keep {count}" : $"{count} 유지";
    internal static string Correct(int? count) => English ? $"Use {count}" : $"{count}클로 정정";
    internal static string MapConflictMessage(int value, int current) => English
        ? $"The map shows {value}. The overlay shows {current}."
        : $"지도에서 {value}클을 읽었습니다. 방송에는 {current}클이 표시됩니다.";
    internal static string PreviousCount(int count) => English
        ? $"Last count: {count}. Waiting for the map before showing it on stream."
        : $"이전 기록은 {count}클입니다. 지도에서 다시 확인한 뒤 방송에 표시합니다.";
    internal static string SourceDescription(string value) => English
        ? $"Shows the current video source name on stream.\n{value}"
        : $"현재 영상 소스 이름을 방송에 표시합니다.\n{value}";
    internal static string ElementDeleted(string name) => English
        ? $"Removed “{name}”."
        : $"‘{name}’ 요소를 삭제했습니다.";
    internal static string LayoutError(int code) => English
        ? $"Could not update the layout (0x{code:X8})."
        : $"배치를 처리하지 못했습니다. (오류 코드 0x{code:X8})";
    internal static string PresetDetails(int count) => English
        ? $"Layers: {count}"
        : $"요소 {count}개";
    internal static string ConfirmOverwrite(string name) => English
        ? $"Overwrite preset “{name}”?"
        : $"‘{name}’ 프리셋을 덮어쓸까요?";
    internal static string SavedPreset(string name) => English
        ? $"Saved preset “{name}”."
        : $"‘{name}’ 프리셋을 저장했습니다.";
    internal static string ConfirmDelete(string name) => English
        ? $"Delete preset “{name}”? The active layout will stay in place."
        : $"‘{name}’ 프리셋을 삭제할까요? 사용 중인 배치는 유지됩니다.";
    internal static string DeletedPreset(string name) => English
        ? $"Deleted preset “{name}”."
        : $"‘{name}’ 프리셋을 삭제했습니다.";
    internal static string LoadedPreset(string name) => English
        ? $"Loaded preset “{name}”."
        : $"‘{name}’ 프리셋을 불러왔습니다.";
    internal static string AppliedPreset(string name) => English
        ? $"Applied “{name}” to OBS."
        : $"‘{name}’ 배치를 방송에 적용했습니다.";
    internal static string FileLocked(string file) => English
        ? $"{file} is in use. Try saving again in a moment."
        : $"{file}을 사용 중입니다. 잠시 후 다시 저장해 주세요.";
    internal static string AccessDenied(string file) => English
        ? $"{file} is in use or cannot be edited with your permissions."
        : $"{file}을 사용 중이거나 수정 권한이 없습니다.";
    internal static string RetrySaving(int code) => English
        ? $"Try saving again in a moment (0x{code:X8})."
        : $"잠시 후 다시 저장해 주세요. (오류 코드 0x{code:X8})";
    internal static string CountChanged(int value) => English
        ? $"Count set to {value}. Will check again on the next map."
        : $"{value}클로 정정했습니다. 다음 지도에서 다시 확인합니다.";
    internal static string CountAccepted(int candidate) => English
        ? $"Count set to {candidate}."
        : $"{candidate}클로 정정했습니다.";
    internal static string Every(double interval) => English
        ? $"every {interval:0.###} s"
        : $"{interval:0.###}초 간격";
    internal static string SourceName(string name) => English
        ? $"Source: {name}"
        : $"소스: {name}";
    internal static string MissingDetector(string name) => English
        ? $"Missing death detector file — {name}"
        : $"사망 감지기 파일이 없습니다. {name}";
    internal static string MissingResource(string name) => English
        ? $"Missing web resource — {name}"
        : $"웹 리소스를 찾을 수 없습니다: {name}";
    internal static string Samples(int count) => English ? $"{count:N0}" : $"{count:N0}건";
    internal static string Matches(int count) => English ? $"Runs: {count}" : $"{count}건";
}
