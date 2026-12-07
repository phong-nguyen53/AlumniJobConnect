using System.Text.Json;

namespace AlumniJobConnect.Features.EmploymentSurveys;

public sealed record SurveyQuestion(string Key, string Label, string[] Options);

// Câu hỏi và lựa chọn được kiểm tra ở máy chủ; không lấy loại khảo sát từ biểu mẫu trả lời.
public static class SurveyTemplates
{
    public static readonly IReadOnlyDictionary<string, string> Types = new Dictionary<string, string> {
        ["Employment"] = "Khảo sát việc làm", ["Study"] = "Khảo sát học tập",
        ["Career"] = "Khảo sát định hướng nghề nghiệp"
    };
    private static readonly SurveyQuestion[] Study = {
        new("Satisfaction", "Bạn hài lòng với việc học hiện tại ở mức nào?", new[] {"Rất hài lòng", "Hài lòng", "Bình thường", "Chưa hài lòng", "Rất chưa hài lòng"}),
        new("Difficulty", "Khó khăn lớn nhất trong học tập của bạn là gì?", new[] {"Chưa có khó khăn đáng kể", "Kiến thức nền còn yếu", "Thiếu thời gian tự học", "Thiếu tài liệu học tập", "Thiếu cơ hội thực hành", "Áp lực học tập hoặc tài chính", "Khác"}),
        new("Resources", "Tài liệu và điều kiện thực hành đáp ứng nhu cầu của bạn ở mức nào?", new[] {"Rất tốt", "Tốt", "Bình thường", "Chưa đáp ứng", "Chưa có cơ hội sử dụng"}),
        new("SupportType", "Hình thức hỗ trợ học tập bạn mong muốn nhất là gì?", new[] {"Không có nhu cầu", "Ôn tập kiến thức nền", "Hướng dẫn phương pháp học", "Bổ sung tài liệu", "Tăng thời lượng thực hành", "Tư vấn học tập", "Khác"})
    };
    private static readonly SurveyQuestion[] Career = {
        new("InterestArea", "Bạn quan tâm đến lĩnh vực nghề nghiệp nào nhất?", new[] {"Công nghệ thông tin", "Kinh tế và quản trị", "Kỹ thuật và công nghệ", "Giáo dục", "Ngoại ngữ và truyền thông", "Lĩnh vực khác", "Chưa xác định"}),
        new("Specialization", "Nếu quan tâm CNTT, hướng chuyên môn nào phù hợp với bạn nhất?", new[] {"Lập trình web", "Lập trình ứng dụng hoặc game", "Trí tuệ nhân tạo và dữ liệu", "An toàn thông tin", "Mạng và hệ thống", "Kiểm thử phần mềm", "Chưa xác định", "Không theo lĩnh vực CNTT"}),
        new("SkillLevel", "Bạn tự đánh giá mức sẵn sàng với nghề nghiệp mong muốn như thế nào?", new[] {"Chưa có kiến thức nền", "Đã có kiến thức cơ bản", "Đã làm bài tập hoặc dự án", "Đã thực tập hoặc làm việc", "Chưa xác định nghề nghiệp"}),
        new("TrainingNeed", "Bạn muốn được hỗ trợ điều gì nhất?", new[] {"Tư vấn chọn hướng nghề nghiệp", "Bồi dưỡng kiến thức chuyên môn", "Kỹ năng mềm và ngoại ngữ", "Viết CV và luyện phỏng vấn", "Tìm nơi thực tập", "Kết nối việc làm", "Không có nhu cầu"}),
        new("DesiredWork", "Môi trường làm việc bạn mong muốn sau khi tốt nghiệp là gì?", new[] {"Doanh nghiệp", "Cơ quan hoặc đơn vị công lập", "Tự kinh doanh hoặc làm tự do", "Học tiếp trước khi đi làm", "Chưa xác định"})
    };
    public static string Label(string? type) => type != null && Types.TryGetValue(type, out var label) ? label : "Khảo sát";
    public static bool Valid(string? type) => type != null && Types.ContainsKey(type);
    public static IReadOnlyList<SurveyQuestion> Questions(string type) => type switch {
        "Study" => Study, "Career" => Career, _ => Array.Empty<SurveyQuestion>()
    };
    public static Dictionary<string, string> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize<Dictionary<string,string>>(json) ?? new(); }
        catch (JsonException) { return new(); }
    }
    public static string Value(string? json, string key) => Parse(json).GetValueOrDefault(key, "Chưa cung cấp");
    public static Dictionary<string,string> Normalize(string type, Dictionary<string,string>? answers)
    {
        var clean = new Dictionary<string,string>();
        foreach (var q in Questions(type)) {
            if (type == "Career" && q.Key == "Specialization"
                && clean.TryGetValue("InterestArea", out var area) && area != "Công nghệ thông tin") {
                clean[q.Key] = "Không theo lĩnh vực CNTT"; continue;
            }
            var value = answers?.GetValueOrDefault(q.Key)?.Trim();
            if (value == null || !q.Options.Contains(value))
                throw new SurveyOperationException($"Vui lòng chọn câu trả lời hợp lệ: {q.Label}");
            clean[q.Key] = value;
        }
        if (type == "Career" && clean["InterestArea"] != "Công nghệ thông tin")
            clean["Specialization"] = "Không theo lĩnh vực CNTT";
        return clean;
    }
}
