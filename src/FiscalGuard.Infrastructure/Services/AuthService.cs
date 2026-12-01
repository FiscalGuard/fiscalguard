using FiscalGuard.Application;
using FiscalGuard.Application.Exceptions;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace FiscalGuard.Infrastructure.Services;

public sealed class AuthService(
    FiscalGuardDbContext db,
    PasswordHasher hasher,
    TokenFactory tokenFactory) : IAuthService
{
    public async Task<AuthResponse> RegisterAsync(RegisterOrganizationRequest request, CancellationToken cancellationToken)
    {
        if (!request.AcceptedTerms)
        {
            throw new BusinessRuleException("Aceite os termos para criar a conta.");
        }

        if (!Regex.IsMatch(request.Password, @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z0-9]).{12,}$"))
        {
            throw new BusinessRuleException("A senha deve ter ao menos 12 caracteres e incluir letras maiúsculas, minúsculas, número e símbolo.");
        }

        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(x => x.Email == email, cancellationToken))
        {
            throw new ResourceConflictException("Este e-mail já está cadastrado. Entre na conta existente ou use outro e-mail.");
        }

        var trialPlan = await db.Plans.SingleAsync(x => x.Code == "trial", cancellationToken);
        var organization = new Organization
        {
            Name = request.OrganizationName,
            Document = request.OfficeDocument,
            Phone = request.Phone
        };
        var user = new AppUser
        {
            Name = request.ResponsibleName,
            Email = email,
            Phone = request.Phone,
            PasswordHash = hasher.Hash(request.Password)
        };

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Organizations.Add(organization);
        db.Users.Add(user);
        db.OrganizationUsers.Add(new OrganizationUser { Organization = organization, User = user, Role = UserRole.Owner });
        db.Subscriptions.Add(new Subscription
        {
            OrganizationId = organization.Id,
            Plan = trialPlan,
            Status = SubscriptionStatus.Trial,
            TrialEndsAt = DateTimeOffset.UtcNow.AddDays(trialPlan.TrialDays)
        });
        db.SubscriptionUsage.Add(new SubscriptionUsage { OrganizationId = organization.Id, ActiveUsersCount = 1 });
        db.AuditLogs.Add(new AuditLog
        {
            OrganizationId = organization.Id,
            Action = "organization.registered",
            EntityName = nameof(Organization),
            EntityId = organization.Id.ToString()
        });

        await db.SaveChangesAsync(cancellationToken);
        var response = await IssueTokensAsync(user, organization.Id, UserRole.Owner, Guid.NewGuid(), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return response;
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email && x.IsActive, cancellationToken)
            ?? throw new UnauthorizedAccessException("Credenciais invalidas.");

        if (!hasher.Verify(request.Password, user.PasswordHash))
        {
            throw new UnauthorizedAccessException("Credenciais invalidas.");
        }

        var membership = await db.OrganizationUsers
            .Where(x => x.UserId == user.Id && x.IsActive)
            .OrderBy(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException("A conta não possui acesso ativo a um escritório. Contate o administrador.");
        return await IssueTokensAsync(user, membership.OrganizationId, membership.Role, Guid.NewGuid(), cancellationToken);
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken)
    {
        var hash = tokenFactory.HashToken(request.RefreshToken);
        var refreshToken = await db.RefreshTokens
            .SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken)
            ?? throw new UnauthorizedAccessException("Refresh token inválido.");

        if (refreshToken.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            throw new UnauthorizedAccessException("Refresh token expirado.");
        }

        if (refreshToken.RevokedAt is not null)
        {
            var replayedSessionTokens = await db.RefreshTokens
                .Where(x => x.SessionId == refreshToken.SessionId && x.RevokedAt == null)
                .ToListAsync(cancellationToken);
            foreach (var token in replayedSessionTokens)
            {
                token.RevokedAt = DateTimeOffset.UtcNow;
            }
            await db.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedAccessException("A sessão foi revogada por reutilização de token.");
        }

        refreshToken.RevokedAt = DateTimeOffset.UtcNow;
        var user = await db.Users.FindAsync([refreshToken.UserId], cancellationToken)
            ?? throw new UnauthorizedAccessException();
        var membership = await db.OrganizationUsers.FirstOrDefaultAsync(
            x => x.UserId == user.Id && x.OrganizationId == refreshToken.OrganizationId && x.IsActive,
            cancellationToken);
        if (!user.IsActive || membership is null)
        {
            throw new UnauthorizedAccessException("Sessao invalida.");
        }

        return await IssueTokensAsync(user, refreshToken.OrganizationId, membership.Role, refreshToken.SessionId, cancellationToken);
    }

    public async Task LogoutAsync(LogoutRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return;
        }

        var tokenHash = tokenFactory.HashToken(request.RefreshToken);
        var refreshToken = await db.RefreshTokens.SingleOrDefaultAsync(
            x => x.TokenHash == tokenHash
                && x.RevokedAt == null,
            cancellationToken);

        if (refreshToken is null)
        {
            return;
        }

        var sessionId = refreshToken.SessionId;
        var now = DateTimeOffset.UtcNow;
        var sessionTokens = await db.RefreshTokens
            .Where(x => x.SessionId == sessionId && x.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var token in sessionTokens)
        {
            token.RevokedAt = now;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<AuthResponse> IssueTokensAsync(
        AppUser user,
        Guid organizationId,
        UserRole role,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var access = tokenFactory.CreateAccessToken(user, organizationId, role, sessionId);
        var refresh = tokenFactory.CreateRefreshToken();

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            OrganizationId = organizationId,
            SessionId = sessionId,
            TokenHash = tokenFactory.HashToken(refresh),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(14)
        });

        await db.SaveChangesAsync(cancellationToken);
        return new AuthResponse(access.Token, refresh, access.ExpiresAt, organizationId, user.Name, role.ToString());
    }
}
