namespace FindBack.Application.Common;

/// <summary>
/// An expected, user-safe failure. Mapped to an RFC 9457 problem response by the API; the message must never
/// contain internal or sensitive detail.
/// </summary>
public class AppException(int statusCode, string code, string message, IDictionary<string, string[]>? errors = null)
    : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
    public IDictionary<string, string[]>? Errors { get; } = errors;

    public static AppException NotFound(string what = "The requested item") =>
        new(404, "not_found", $"{what} was not found.");

    public static AppException Forbidden(string message = "You do not have permission to perform this action.") =>
        new(403, "forbidden", message);

    public static AppException Conflict(string code, string message) => new(409, code, message);

    public static AppException BadRequest(string code, string message) => new(400, code, message);

    public static AppException Validation(string field, string message) =>
        new(400, "validation_failed", "One or more fields are invalid.", new Dictionary<string, string[]> { [field] = [message] });

    public static AppException Unauthorized(string code, string message) => new(401, code, message);
}
