namespace ProductAuction.API.Common;

public class ServiceResult
{
    public int StatusCode { get; set; }
    public bool Forbid { get; set; }
    public object? Body { get; set; }

    public static ServiceResult Ok(object? body = null) => new() { StatusCode = 200, Body = body };
    public static ServiceResult Created(object? body = null) => new() { StatusCode = 201, Body = body };
    public static ServiceResult NoContent() => new() { StatusCode = 204, Body = null };
    public static ServiceResult BadRequest(object? body = null) => new() { StatusCode = 400, Body = body };
    public static ServiceResult Unauthorized(object? body = null) => new() { StatusCode = 401, Body = body };
    public static ServiceResult Forbidden(object? body = null, bool noBody = false) => new() { StatusCode = 403, Forbid = noBody, Body = body };
    public static ServiceResult NotFound(object? body = null) => new() { StatusCode = 404, Body = body };
    public static ServiceResult Conflict(object? body = null) => new() { StatusCode = 409, Body = body };
    public static ServiceResult Fail(int statusCode, object? body = null) => new() { StatusCode = statusCode, Body = body };
}
