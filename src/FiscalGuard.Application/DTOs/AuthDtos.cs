using System.ComponentModel.DataAnnotations;

namespace FiscalGuard.Application;

public sealed record RegisterOrganizationRequest(
    [param: Required, StringLength(160, MinimumLength = 2)]
    string ResponsibleName,
    [param: Required, StringLength(180, MinimumLength = 2)]
    string OrganizationName,
    [param: Required, EmailAddress, StringLength(180)]
    string Email,
    [param: Required, MinLength(12), RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z0-9]).+$", ErrorMessage = "A senha deve ter letra maiúscula, minúscula, número e símbolo.")]
    string Password,
    [param: Phone]
    string? Phone,
    [param: StringLength(20)]
    string? OfficeDocument,
    bool AcceptedTerms);

public sealed record LoginRequest(
    [param: Required, EmailAddress, StringLength(180)] string Email,
    [param: Required] string Password);

public sealed record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAt,
    Guid OrganizationId,
    string Name,
    string Role);

public sealed record RefreshRequest([param: Required] string RefreshToken);

public sealed record LogoutRequest([param: Required] string RefreshToken);
