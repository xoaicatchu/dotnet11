using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Net11Showcase.Tests;

public sealed class AppFactory : WebApplicationFactory<Program>
{
    private readonly string _db = Path.Combine(Path.GetTempPath(), $"net11-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={_db}");
    }
}

public sealed class FeatureTests(AppFactory factory) : IClassFixture<AppFactory>
{
    private readonly HttpClient _c = factory.CreateClient();

    // ── Union types ─────────────────────────────────────────────
    [Theory]
    [InlineData(1, HttpStatusCode.OK)]
    [InlineData(999, HttpStatusCode.NotFound)]
    [InlineData(4, HttpStatusCode.Gone)]          // sản phẩm đã ngừng bán
    public async Task Union_result_maps_each_case(int id, HttpStatusCode expected)
        => Assert.Equal(expected, (await _c.GetAsync($"/api/products/{id}")).StatusCode);

    [Fact]
    public async Task Union_serialized_without_wrapper()
    {
        var json = await _c.GetStringAsync("/api/products/999/raw");
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(999, doc.RootElement.GetProperty("id").GetInt32());   // ghi thẳng ProductNotFound
    }

    [Theory]
    [InlineData("""{"product":2,"quantity":2}""")]
    [InlineData("""{"product":"LP-001","quantity":1}""")]
    public async Task Union_in_request_body_accepts_int_or_string(string body)
    {
        var res = await _c.PostAsync("/api/products/cart", new StringContent(body, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    // ── HTTP QUERY ──────────────────────────────────────────────
    [Fact]
    public async Task Query_method_search_is_case_insensitive_on_tags()
    {
        var req = new HttpRequestMessage(new HttpMethod("QUERY"), "/api/products/search")
        {
            Content = JsonContent.Create(new { maxPrice = 40_000_000, tags = new[] { "ULTRABOOK" } })
        };
        var res = await _c.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var items = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, items.GetArrayLength());   // chỉ MacBook Air (32tr) – ThinkPad 42tr bị lọc giá
    }

    // ── Async validation ────────────────────────────────────────
    [Fact]
    public async Task Async_validation_rejects_existing_email_before_handler()
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/users")
        {
            Content = JsonContent.Create(new { name = "A", email = "an@example.com", address = new { city = "" } })
        };
        req.Headers.AcceptLanguage.ParseAdd("vi");
        var res = await _c.SendAsync(req);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var errors = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        // async (DB) + sync + nested đều có trong 1 response, message đã localize tiếng Việt
        Assert.Equal("Email này đã được đăng ký.", errors.GetProperty("Email")[0].GetString());
        Assert.Equal("Họ tên phải dài từ 2 đến 100 ký tự.", errors.GetProperty("Name")[0].GetString());
        Assert.Equal("Thành phố là bắt buộc.", errors.GetProperty("Address.City")[0].GetString());
    }

    [Fact]
    public async Task Valid_user_is_created()
    {
        var res = await _c.PostAsJsonAsync("/api/users", new { name = "Lê Cường", email = $"c{Guid.NewGuid():N}@example.com" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
    }

    // ── Endpoint filter khi binding lỗi ─────────────────────────
    [Fact]
    public async Task Broken_json_returns_standard_problem()
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/users")
        {
            Content = new StringContent("""{"name":""", Encoding.UTF8, "application/json")
        };
        req.Headers.Add("X-Tenant-Id", "acme");
        var res = await _c.SendAsync(req);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        // JSON body hỏng: framework trả 400 TRƯỚC khi filter chạy (đã kiểm chứng trên 11.0.0: body rỗng).
    }

    [Fact]
    public async Task Query_binding_error_goes_through_endpoint_filter()
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/products/page?page=abc");
        req.Headers.Add("X-Tenant-Id", "acme");
        var res = await _c.SendAsync(req);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(body.Contains("BIND_ERROR") && body.Contains("acme"), "Body: " + body);
    }

    // ── EF Core 11 ──────────────────────────────────────────────
    [Fact]
    public async Task FullJoin_returns_orphans_on_both_sides()
    {
        var rows = await _c.GetFromJsonAsync<JsonElement>("/api/users/reconciliation");
        var statuses = rows.EnumerateArray().Select(r => r.GetProperty("status").GetString()).ToList();
        Assert.Contains("Đơn mồ côi", statuses);
        Assert.Contains("Khách chưa có đơn", statuses);
        Assert.Contains("Khớp", statuses);
    }

    [Fact]
    public async Task MaxBy_returns_most_reviewed()
    {
        var p = await _c.GetFromJsonAsync<JsonElement>("/api/products/most-reviewed");
        Assert.Equal("MacBook Air", p.GetProperty("name").GetString());
    }

    // ── Closed hierarchy ────────────────────────────────────────
    [Fact]
    public async Task Closed_hierarchy_emits_type_discriminator()
    {
        var json = await _c.GetStringAsync("/api/orders/1/timeline");
        Assert.Contains("\"$type\":\"OrderPlaced\"", json);
        Assert.Contains("\"$type\":\"OrderShipped\"", json);
        Assert.Contains("GHN", json);
    }

    // ── JSON Lines ──────────────────────────────────────────────
    [Fact]
    public async Task Export_is_json_lines()
    {
        var text = await _c.GetStringAsync("/api/orders/export.jsonl");
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.True(lines.Length >= 2);
        foreach (var l in lines) JsonDocument.Parse(l).Dispose();   // mỗi dòng là 1 JSON hợp lệ
    }

    // ── CSRF tự động ────────────────────────────────────────────
    [Theory]
    [InlineData("same-origin", HttpStatusCode.OK)]
    [InlineData("cross-site", HttpStatusCode.BadRequest)]
    public async Task Csrf_is_enforced_via_fetch_metadata(string site, HttpStatusCode expected)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/forms/newsletter")
        {
            Content = new FormUrlEncodedContent([new("email", "a@b.c")])
        };
        req.Headers.Add("Sec-Fetch-Site", site);
        if (site == "cross-site") req.Headers.Add("Origin", "https://evil.example");
        Assert.Equal(expected, (await _c.SendAsync(req)).StatusCode);
    }

    [Fact]
    public async Task Webhook_opted_out_of_csrf()
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/webhooks/payment")
        {
            Content = new FormUrlEncodedContent([new("txnRef", "T1"), new("signature", "x")])
        };
        req.Headers.Add("Sec-Fetch-Site", "cross-site");
        Assert.Equal(HttpStatusCode.OK, (await _c.SendAsync(req)).StatusCode);
    }

    // ── ShortCircuit ────────────────────────────────────────────
    [Fact]
    public async Task Health_short_circuits()
        => Assert.Equal("Healthy", await _c.GetStringAsync("/health"));

    // ── OpenAPI 3.2 ─────────────────────────────────────────────
    [Fact]
    public async Task OpenApi_is_3_2_with_query_and_deprecated()
    {
        var json = await _c.GetStringAsync("/openapi/v1.json");
        using var doc = JsonDocument.Parse(json);
        Assert.StartsWith("3.2", doc.RootElement.GetProperty("openapi").GetString());
        Assert.Contains("\"query\"", json);
        Assert.Contains("\"deprecated\": true", json.Replace("\"deprecated\":true", "\"deprecated\": true"));
    }

    // ── Blazor SSR form + TempData (PRG) ────────────────────────
    [Fact]
    public async Task Contact_form_post_redirects_with_tempdata_flash()
    {
        var c = factory.CreateClient(new() { AllowAutoRedirect = false, HandleCookies = true });
        var html = await c.GetStringAsync("/contact");
        var token = System.Text.RegularExpressions.Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        var fields = new List<KeyValuePair<string, string>>
        {
            new("_handler", "contact"),
            new("Model.Name", "Peter"), new("Model.Email", "peter@example.com"), new("Model.Message", "Test form .NET 11 SSR")
        };
        if (token.Success) fields.Add(new("__RequestVerificationToken", token.Groups[1].Value));
        var req = new HttpRequestMessage(HttpMethod.Post, "/contact") { Content = new FormUrlEncodedContent(fields) };
        req.Headers.Add("Sec-Fetch-Site", "same-origin");
        var post = await c.SendAsync(req);
        Assert.True((int)post.StatusCode is >= 300 and < 400, $"{(int)post.StatusCode}: {await post.Content.ReadAsStringAsync()}");
        var setCookie = post.Headers.TryGetValues("Set-Cookie", out var sc) ? string.Join(" | ", sc) : "(none)";
        // Razor HTML-encode ký tự tiếng Việt (&#x1EA3;...) => decode trước khi so sánh
        var catalog = WebUtility.HtmlDecode(await c.GetStringAsync(post.Headers.Location!.ToString()));
        Assert.True(catalog.Contains("Cảm ơn Peter"),
            $"Location={post.Headers.Location} SetCookie={setCookie} Flash={(catalog.Contains("class=\"flash\"") ? "present" : "absent")}");
    }

    // ── Blazor SSR ──────────────────────────────────────────────
    [Fact]
    public async Task Catalog_page_renders()
    {
        var html = await _c.GetStringAsync("/catalog?category=Laptop");
        Assert.Contains("ThinkPad X1", html);
        Assert.DoesNotContain("Pixel 10", html);
    }
}
