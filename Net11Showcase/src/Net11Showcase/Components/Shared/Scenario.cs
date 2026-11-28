namespace Net11Showcase.Components.Shared;

// Một nút "chạy thật": gọi endpoint cùng origin, kết quả hiện ngay trong thẻ.
public sealed record Run(string Label, string Method, string Url, string? Body = null,
                         bool Sse = false, int Repeat = 1, bool HeadersOnly = false);

public sealed record Scenario(string Area, string Feature, string Problem, string Story,
                              string Before, string After, string Value, string? Caveat = null,
                              Run[]? Runs = null, string? Link = null, string? LinkText = null);

public sealed record Stat(string Number, string Text);
public sealed record Pitfall(string Symptom, string Cause);
