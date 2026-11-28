// File dùng chung cho các file-based app – được kéo vào bằng `#:include common.cs`.
// ★ .NET 11 SDK — #:include: tách file-based app thành nhiều file mà KHÔNG cần tạo .csproj.
// .NET 10: file-based app chỉ 1 file (#:include mới có từ SDK 10.0.300 trở lên; ổn định ở SDK 11).

static class Env
{
    public static string Get(string name, string fallback) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;
}

static class SkuTools
{
    // ★ C# 15 — labeled break/continue: thoát vòng lặp lồng nhau không cần cờ bool / goto.
    // .NET 10: bool found = false; ... if (found) break; ở mỗi tầng.
    public static (int Batch, string Sku)? FirstDuplicate(IReadOnlyList<string[]> batches)
    {
        HashSet<string> seen = [with(StringComparer.OrdinalIgnoreCase)];
        (int, string)? hit = null;

        outer:
        for (var b = 0; b < batches.Count; b++)
        {
            foreach (var sku in batches[b])
            {
                if (string.IsNullOrWhiteSpace(sku)) continue;   // continue vòng trong như thường
                if (!seen.Add(sku)) { hit = (b, sku); break outer; }
            }
        }
        return hit;
    }
}
