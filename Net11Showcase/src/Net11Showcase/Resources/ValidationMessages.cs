namespace Net11Showcase.Resources;

/// <summary>
/// Marker type cho shared resource ValidationMessages.*.resx.
/// AddValidation() .NET 11 lấy IStringLocalizer qua ValidationOptions.LocalizerProvider;
/// Program.cs trỏ provider về typeof(ValidationMessages) để gom message vào 1 file.
/// </summary>
public sealed class ValidationMessages;
