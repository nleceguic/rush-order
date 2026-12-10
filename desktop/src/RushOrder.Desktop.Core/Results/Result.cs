namespace RushOrder.Desktop.Core.Results;

public enum ApiErrorKind
{
    /// <summary>The API could not be reached: refused connection, timeout or an open circuit.</summary>
    Offline,
    Unauthorized,
    Forbidden,
    NotFound,
    /// <summary>The API answered with an error status other than the ones above.</summary>
    Server,
    /// <summary>The API answered 2xx but the body was missing or did not match the contract.</summary>
    InvalidResponse,
}

/// <param name="Code">The API's stable reason for refusing a change, such as "bill.busy"; null when it gave none.</param>
public sealed record ApiError(
    ApiErrorKind Kind, string Message, int? StatusCode = null, Exception? Exception = null, string? Code = null);

/// <summary>The value of an operation with no payload.</summary>
public readonly record struct Unit
{
    public static readonly Unit Value = default;
}

public readonly struct Result<T>
{
    public bool IsSuccess { get; }
    public T? Value { get; }
    public ApiError? Error { get; }

    private Result(bool isSuccess, T? value, ApiError? error)
    {
        IsSuccess = isSuccess;
        Value = value;
        Error = error;
    }

    public static Result<T> Ok(T value) => new(true, value, null);
    public static Result<T> Fail(ApiError error) => new(false, default, error);

    public Result<TOut> Map<TOut>(Func<T, TOut> map) =>
        IsSuccess ? Result<TOut>.Ok(map(Value!)) : Result<TOut>.Fail(Error!);
}
