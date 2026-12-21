using System.Text;
using System.Text.RegularExpressions;
namespace TodoFly;

internal sealed record DateHints(DateTime Date, bool Timed)
{
    static Regex Pattern(string value) => new(value, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        TimeSpan.FromMilliseconds(100));

    // Only one date in the title. Delimiters on both ends avoid versions, IDs and addresses.
    static readonly Regex Day = Pattern(
        @"(?<![\dA-Za-z./_￥$¥])(?:(?:(?<year>20\d\d)[年./-]\s*)?(?<month>\d{1,2})\s*(?<sep>[月./-])\s*(?<day>\d{1,2})[日号]?)(?![\dA-Za-z_]|[./-]\d|%|块|元|万|公斤|千克|米|分贝|度|倍|折|亿|章|节|题|版|学分|美元|人民币)|(?<relative>大后天|后天|明天|今天|今晚|明早|明晚|明日|今日)|(?<week>下下|下个?|这|本)?(?:周|星期|礼拜)(?<weekday>[一二三四五六日天])");
    static readonly Regex Clock = Pattern(
        @"(?<part>上午|中午|下午|晚上|早上|傍晚|凌晨|晚|早)?\s*(?<!\d)(?<hour>\d{1,2}|十[一二]?|[一二两三四五六七八九])\s*(?:(?:[:]\s*(?<minute>\d{1,2}))|[点时]\s*(?:(?<minute>\d{1,2})分?|(?<half>半)|整)?)(?!\d|[:])\s*(?<ampm>am|pm)?");
    static readonly Regex Ambiguous = Pattern(
        @"https?://|www\.|版本|编号|单价|价格|售价|余额|金额|共计|花费|体重|身高|折扣|利率|汇率|分数|小数|章节|页码|得分|第\s*\d+[.]\d+|(?:^|[^\w])v\s*\d+[.]\d+|[￥$¥€£]\s*\d|(?:每|隔)(?:个|两|[0-9]+)?(?:天|日|周|月|年|星期|礼拜)|\b(?:every|version|release|build)\b|(?:\d|日|号)\s*(?:~|至|到|–|—)\s*\d+\s*(?:日|号|月|[./-])|\d{1,2}\s*[./-]\s*\d{1,2}\s*(?:元|块|kg|km|ml|cm|mm|GB|MB|%|折|分|美元|人民币)(?![a-z])");
    static readonly Regex BareTime = Pattern(@"\d+\s*[:点时]\s*\d*|(?:上午|下午|晚上|中午|早上|傍晚|凌晨)\s*\d|(?:上午|中午|下午|晚上|早上|傍晚|凌晨)\s*$");

    public static DateHints? From(Entry item, DateTime now)
    {
        if (item.Due != null || item.Deadline != null || item.Rule != null || item.Title.Length > 2048) return null;
        try
        {
            var text = item.Title.Normalize(NormalizationForm.FormKC);
            if (Ambiguous.IsMatch(text)) return null;
            var matches = Day.Matches(text);
            if (matches.Count != 1) return null;
            if (Regex.IsMatch(text, @"\d{1,2}[-./月]\d{1,2}[日号]?\s*(?:到|至|—|–|~|-)\s*\d{1,2}(?!\d)") &&
                !Regex.IsMatch(text, @"20\d\d-\d{1,2}-\d{1,2}")) return null;
            var match = matches[0];
            string Field(string name) => match.Groups[name].Value;
            var relative = Field("relative");
            DateTime date;
            var origin = item.Created?.Date ?? now.Date;
            if (Field("month") != "")
            {
                int month = int.Parse(Field("month")), day = int.Parse(Field("day"));
                int year = Field("year") == "" ? origin.Year : int.Parse(Field("year"));
                if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return null;
                date = new DateTime(year, month, day);
                // Keep recent missed dates. Resolve a year boundary from the date of creation.
                if (Field("year") == "" && date < origin.AddDays(-7))
                {
                    if (day > DateTime.DaysInMonth(year + 1, month)) return null;
                    date = new DateTime(year + 1, month, day);
                }
                if (Field("sep") != "月" && Field("year") == "" && match.Index > 0 &&
                   text[match.Index - 1] == '-' && match.Index > 1 && char.IsDigit(text[match.Index - 2])) return null;
            }
            else
            {
                // Older imported text like "明天" has no reliable reference point.
                if ((now.Date - origin).TotalDays > 2 || item.Created == null) return null;
                if (relative != "")
                {
                    date = origin.AddDays(relative switch { "大后天" => 3, "后天" => 2, "明天" or "明早" or "明晚" or "明日" => 1, _ => 0 });
                }
                else
                {
                    int target = "一二三四五六日天".IndexOf(Field("weekday"), StringComparison.Ordinal);
                    int delta = Math.Min(6, target) - ((int)origin.DayOfWeek + 6) % 7;
                    date = origin.AddDays(delta + (Field("week") switch { "下下" => 14, "下" or "下个" => 7, "" when delta < 0 => 7, _ => 0 }));
                }
            }
            var rest = text.Remove(match.Index, match.Length).Insert(match.Index, " ");
            var clocks = Clock.Matches(rest);
            if (clocks.Count > 1) return null;
            if (clocks.Count == 0) return BareTime.IsMatch(rest) ? null : new(date, false);
            var clock = clocks[0];
            if (BareTime.IsMatch(rest.Remove(clock.Index, clock.Length))) return null;
            var raw = clock.Groups["hour"].Value;
            if (!int.TryParse(raw, out var hour)) hour = raw switch { "两" => 2, "十" => 10, "十一" => 11, "十二" => 12, _ => "零一二三四五六七八九".IndexOf(raw, StringComparison.Ordinal) };
            var min = clock.Groups["half"].Success ? 30 : clock.Groups["minute"].Success ? int.Parse(clock.Groups["minute"].Value) : 0;
            var half = clock.Groups["part"].Value;
            if (half == "") half = relative switch { "今晚" or "明晚" => "晚上", "明早" => "早上", _ => clock.Groups["ampm"].Value.ToLowerInvariant() };
            if (hour is < 0 or > 23 || min > 59) return null;
            if (half is "下午" or "晚上" or "晚" or "傍晚" or "pm" || (half == "中午" && hour <= 5))
            {
                if (hour < 12) hour += 12;
            }
            else if ((half is "am" or "凌晨" or "上午") && hour == 12) hour = 0;
            var when = date.AddHours(hour).AddMinutes(min);
            return TimeZoneInfo.Local.IsInvalidTime(when) ? null : new(when, true);
        }
        catch (Exception ex) when (ex is RegexMatchTimeoutException or ArgumentException or FormatException) { return null; }
    }
}
