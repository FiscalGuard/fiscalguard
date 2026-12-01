using FiscalGuard.Application;
using FiscalGuard.Application.Exceptions;
using FiscalGuard.Domain;
using Microsoft.EntityFrameworkCore;

namespace FiscalGuard.Infrastructure.Services;

public sealed class IssueService(FiscalGuardDbContext db, ICurrentUserContext currentUser) : IIssueService
{
    public async Task<IReadOnlyList<FiscalIssueDto>> ListAsync(IssueStatus? status, CancellationToken cancellationToken)
    {
        var organizationId = currentUser.OrganizationId;
        var query = db.FiscalIssues
            .AsNoTracking()
            .Where(x => x.OrganizationId == organizationId);

        if (status.HasValue) query = query.Where(x => x.Status == status.Value);

        return await query
            .OrderBy(x => x.DueAt == null)
            .ThenBy(x => x.DueAt)
            .ThenByDescending(x => x.Severity)
            .ThenByDescending(x => x.DetectedAt)
            .Take(200)
            .Select(x => new FiscalIssueDto(
                x.Id, x.CompanyId, x.Company!.LegalName, x.Type, x.Title, x.Description,
                x.Severity, x.Status, x.DetectedAt, x.Recommendation, x.EvidenceType,
                x.AssignedToUserId,
                db.OrganizationUsers.Where(member => member.OrganizationId == organizationId && member.UserId == x.AssignedToUserId)
                    .Select(member => member.User!.Name).FirstOrDefault(),
                x.DueAt, x.Decision, x.Notes))
            .ToListAsync(cancellationToken);
    }

    public async Task<FiscalIssueDetailsDto> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await ToDetailsDtoAsync(await GetIssueAsync(id, cancellationToken), cancellationToken);

    public async Task<FiscalIssueDetailsDto> UpdateStatusAsync(Guid id, UpdateIssueStatusRequest request, CancellationToken cancellationToken)
    {
        var issue = await GetIssueAsync(id, cancellationToken);
        var decision = issue.Decision;
        if (request.Status is IssueStatus.Resolved or IssueStatus.Ignored && string.IsNullOrWhiteSpace(decision))
            decision = "Status encerrado pelo fluxo legado; registrar a justificativa profissional no acompanhamento do caso.";
        var caseRequest = new UpdateIssueCaseRequest(request.Status, issue.AssignedToUserId, issue.DueAt, decision, request.Notes);
        return await UpdateCaseAsync(issue, caseRequest, cancellationToken);
    }

    public async Task<FiscalIssueDetailsDto> UpdateCaseAsync(Guid id, UpdateIssueCaseRequest request, CancellationToken cancellationToken)
    {
        var issue = await GetIssueAsync(id, cancellationToken);
        return await UpdateCaseAsync(issue, request, cancellationToken);
    }

    private async Task<FiscalIssueDetailsDto> UpdateCaseAsync(FiscalIssue issue, UpdateIssueCaseRequest request, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Status)) throw new BusinessRuleException("Selecione um status válido para o caso.");
        var decision = Clean(request.Decision, 2000);
        if (request.Status is IssueStatus.Resolved or IssueStatus.Ignored && string.IsNullOrWhiteSpace(decision))
            throw new BusinessRuleException("Registre a decisão profissional antes de concluir ou desconsiderar o caso.");

        if (request.AssignedToUserId.HasValue)
        {
            var isMember = await db.OrganizationUsers.AnyAsync(x =>
                x.OrganizationId == currentUser.OrganizationId && x.UserId == request.AssignedToUserId &&
                x.IsActive && x.User != null && x.User.IsActive, cancellationToken);
            if (!isMember) throw new BusinessRuleException("O responsável selecionado não pertence à equipe ativa deste escritório.");
        }

        var oldStatus = issue.Status;
        var oldAssignee = issue.AssignedToUserId;
        var oldDueAt = issue.DueAt;
        var oldDecision = issue.Decision;
        var oldNotes = issue.Notes;
        var dueAt = request.DueAt?.ToUniversalTime();
        var notes = Clean(request.Notes, 4000);
        var changed = oldStatus != request.Status || oldAssignee != request.AssignedToUserId || oldDueAt != dueAt ||
            !string.Equals(oldDecision, decision, StringComparison.Ordinal) || !string.Equals(oldNotes, notes, StringComparison.Ordinal);

        if (changed)
        {
            issue.Status = request.Status;
            issue.AssignedToUserId = request.AssignedToUserId;
            issue.DueAt = dueAt;
            issue.Decision = decision;
            issue.Notes = notes;
            issue.ResolvedAt = request.Status is IssueStatus.Resolved or IssueStatus.Ignored
                ? issue.ResolvedAt ?? DateTimeOffset.UtcNow
                : null;

            var action = oldStatus != request.Status ? "status_changed" :
                oldAssignee != request.AssignedToUserId ? "assignee_changed" :
                oldDueAt != dueAt ? "deadline_changed" :
                !string.Equals(oldDecision, decision, StringComparison.Ordinal) ? "decision_recorded" : "note_added";
            db.FiscalIssueHistory.Add(new FiscalIssueHistory
            {
                OrganizationId = currentUser.OrganizationId,
                FiscalIssueId = issue.Id,
                PreviousStatus = oldStatus,
                NewStatus = request.Status,
                Action = action,
                ActorUserId = currentUser.UserId,
                PreviousAssigneeUserId = oldAssignee,
                NewAssigneeUserId = request.AssignedToUserId,
                PreviousDueAt = oldDueAt,
                NewDueAt = dueAt,
                PreviousDecision = oldDecision,
                NewDecision = decision,
                Notes = notes
            });
            db.AuditLogs.Add(new AuditLog
            {
                OrganizationId = currentUser.OrganizationId,
                UserId = currentUser.UserId,
                Action = "issue.case.updated",
                EntityName = nameof(FiscalIssue),
                EntityId = issue.Id.ToString(),
                BeforeValues = $"status={oldStatus}; assignee={oldAssignee}; dueAt={oldDueAt:O}; decision={oldDecision}",
                AfterValues = $"status={request.Status}; assignee={request.AssignedToUserId}; dueAt={dueAt:O}; decision={decision}"
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        return await ToDetailsDtoAsync(issue, cancellationToken);
    }

    private Task<FiscalIssue> GetIssueAsync(Guid id, CancellationToken cancellationToken) => db.FiscalIssues
        .Include(x => x.Company)
        .SingleAsync(x => x.Id == id && x.OrganizationId == currentUser.OrganizationId, cancellationToken);

    private async Task<FiscalIssueDetailsDto> ToDetailsDtoAsync(FiscalIssue issue, CancellationToken cancellationToken)
    {
        var organizationId = currentUser.OrganizationId;
        var historyRows = await db.FiscalIssueHistory.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.FiscalIssueId == issue.Id)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.Id, x.Action, x.PreviousStatus, x.NewStatus, x.PreviousAssigneeUserId,
                x.NewAssigneeUserId, x.PreviousDueAt, x.NewDueAt, x.PreviousDecision, x.NewDecision, x.Notes,
                x.ActorUserId, x.CreatedAt })
            .ToListAsync(cancellationToken);
        var userIds = historyRows
            .SelectMany(x => new[] { x.ActorUserId, x.PreviousAssigneeUserId, x.NewAssigneeUserId })
            .Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList();
        if (issue.AssignedToUserId.HasValue) userIds.Add(issue.AssignedToUserId.Value);
        var names = await db.OrganizationUsers.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && userIds.Contains(x.UserId))
            .Select(x => new { x.UserId, x.User!.Name }).ToDictionaryAsync(x => x.UserId, x => x.Name, cancellationToken);
        names.TryGetValue(issue.AssignedToUserId ?? Guid.Empty, out var assigneeName);
        return new FiscalIssueDetailsDto(
            issue.Id, issue.CompanyId, issue.Company!.LegalName, issue.Type, issue.Title, issue.Description,
            issue.Severity, issue.Status, issue.Origin, issue.ExternalIdentifier, issue.DetectedAt,
            issue.UpdatedAt, issue.ResolvedAt, issue.Notes, issue.Recommendation, issue.EvidenceType,
            issue.DeduplicationKey, issue.AssignedToUserId, assigneeName, issue.DueAt, issue.Decision,
            historyRows.Select(x => new FiscalIssueHistoryDto(x.Id, x.Action, x.PreviousStatus, x.NewStatus,
                x.PreviousAssigneeUserId, x.NewAssigneeUserId,
                x.PreviousAssigneeUserId is Guid oldId && names.TryGetValue(oldId, out var oldName) ? oldName : null,
                x.NewAssigneeUserId is Guid newId && names.TryGetValue(newId, out var newName) ? newName : null,
                x.PreviousDueAt, x.NewDueAt, x.PreviousDecision, x.NewDecision, x.Notes,
                x.ActorUserId is Guid actorId && names.TryGetValue(actorId, out var actorName) ? actorName : null,
                x.CreatedAt)).ToList());
    }

    private static string? Clean(string? value, int maxLength)
    {
        var cleaned = value?.Trim();
        if (string.IsNullOrEmpty(cleaned)) return null;
        if (cleaned.Length > maxLength) throw new BusinessRuleException($"O texto deve ter no máximo {maxLength} caracteres.");
        return cleaned;
    }
}
