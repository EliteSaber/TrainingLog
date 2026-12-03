namespace TrainingLog.Core;

/// <summary>Файл в неподдерживаемой кодировке (например, UTF-16).</summary>
/// <remarks>
/// Наследник <see cref="NotSupportedException"/>, чтобы прежние `catch (NotSupportedException)` не
/// меняли поведение. Пользовательский текст не показывается из Core: строку выбирает WPF-слой по
/// языку. В `Message` остаётся техническое название кодировки (`UTF-16`), а не локализованный текст.
/// </remarks>
public sealed class UnsupportedEncodingException : NotSupportedException
{
    public UnsupportedEncodingException(string message)
        : base(message)
    {
    }
}
