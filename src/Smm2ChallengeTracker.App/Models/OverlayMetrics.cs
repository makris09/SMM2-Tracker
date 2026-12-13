namespace Smm2ChallengeTracker.App.Models;

internal sealed record OverlayMetric(string Key, string Name, string Sample, bool Animated = false);

internal static class OverlayMetrics
{
    internal static readonly IReadOnlyList<OverlayMetric> Kinds =
    [
        new("course-time", "플레이 시간", "00:12:34", Animated: true),
        new("course-code", "맵 코드", "ABC-123-XYZ", Animated: true),
        new("course-clears", "어마챌 클리어 수", "50"),
        new("course-deaths", "사망 횟수", "8", Animated: true),
        new("course-title", "맵 제목", "구름 위의 산책", Animated: true),
        new("course-creator", "제작자", "하늘별", Animated: true),
        new("course-status", "현재 상태", "플레이 중"),
        new("course-mode", "모드", "어마챌"),
        new("course-attempt", "회차", "1회차"),
        new("course-lives", "목숨", "9"),
        new("course-note", "오류 안내", "영상 연결 확인"),
        new("course-source", "영상 소스", "캡처보드")
    ];

    internal static OverlayMetric? Find(string key) => Kinds.FirstOrDefault(item => item.Key == key);
}
