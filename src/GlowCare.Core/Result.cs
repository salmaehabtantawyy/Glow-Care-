namespace GlowCare.Core;

/// <summary>Errors are codes so the UI can show a clear message in either language.</summary>
public sealed record Error(string Field, string Code);

public sealed record Result<T>(T? Value, IReadOnlyList<Error> Errors)
{
    public bool Ok => Errors.Count == 0;
    public static Result<T> Success(T value) => new(value, []);
    public static Result<T> Fail(params Error[] errors) => new(default, errors);
    public static Result<T> Fail(string field, string code) => new(default, [new Error(field, code)]);
}
