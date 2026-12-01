namespace FiscalGuard.Application.Exceptions;

public sealed class BusinessRuleException(string message) : InvalidOperationException(message);

public sealed class ResourceConflictException(string message) : Exception(message);

public sealed class ResourceNotFoundException(string message) : Exception(message);

