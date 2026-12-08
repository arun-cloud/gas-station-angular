namespace GasStation.Application.Common;

/// <summary>Base for errors that map to a specific HTTP status in the API.</summary>
public abstract class AppException(string message) : Exception(message)
{
    public abstract int StatusCode { get; }
    public abstract string Code { get; }
}

public sealed class NotFoundException(string entity, object key)
    : AppException($"{entity} '{key}' was not found.")
{
    public override int StatusCode => 404;
    public override string Code => "not_found";
}

public sealed class ConflictException(string message) : AppException(message)
{
    public override int StatusCode => 409;
    public override string Code => "conflict";
}

public sealed class ForbiddenException(string message = "You do not have permission to perform this action.")
    : AppException(message)
{
    public override int StatusCode => 403;
    public override string Code => "forbidden";
}

public sealed class UnauthorizedException(string message = "Invalid credentials.") : AppException(message)
{
    public override int StatusCode => 401;
    public override string Code => "unauthorized";
}

public sealed class BusinessRuleException(string message) : AppException(message)
{
    public override int StatusCode => 422;
    public override string Code => "business_rule";
}
