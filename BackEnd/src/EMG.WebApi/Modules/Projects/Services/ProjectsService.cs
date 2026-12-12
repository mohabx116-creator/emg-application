using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.Projects.Repositories;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.ExecutionMonitoring.Services;

namespace EMG.Api.Modules.Projects.Services;

public sealed class ProjectsService(IProjectsRepository repository, IFinalAccountsService? finalAccountsService = null, IExecutionMonitoringService? executionMonitoringService = null) : IProjectsService
{
    public async Task<IReadOnlyList<ProjectSummary>> GetProjectsAsync(int? userId, bool isAdmin, CancellationToken cancellationToken) =>
        await AddFinancialSummariesAsync(await repository.GetProjectsAsync(userId, isAdmin, cancellationToken), userId, isAdmin, cancellationToken);

    public async Task<ProjectSummary?> GetProjectAsync(int id, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var project = await repository.GetProjectAsync(id, userId, isAdmin, cancellationToken);
        if (project is null || finalAccountsService is null) return project;
        return await AddFinancialSummaryAsync(project, userId, isAdmin, cancellationToken);
    }

    public async Task<ProjectSummary> CreateAsync(CreateProjectRequest request, CancellationToken cancellationToken, int? actorUserId = null)
    {
        var project = await repository.CreateAsync(request, cancellationToken, actorUserId);
        if (executionMonitoringService is not null && actorUserId is int actor) await executionMonitoringService.SynchronizeProjectAsync(project.Id, actor, cancellationToken);
        return project;
    }

    public async Task<ProjectSummary?> UpdateAsync(int id, UpdateProjectRequest request, CancellationToken cancellationToken, int? actorUserId = null)
    {
        var project = await repository.UpdateAsync(id, request, cancellationToken, actorUserId);
        if (project is not null && executionMonitoringService is not null && actorUserId is int actor) await executionMonitoringService.SynchronizeProjectAsync(id, actor, cancellationToken);
        return project;
    }

    public Task<ProjectSummary?> DecideImportAsync(int id, bool approve, string? notes, int? userId, CancellationToken cancellationToken) => repository.DecideImportAsync(id, approve, notes, userId, cancellationToken);

    private async Task<IReadOnlyList<ProjectSummary>> AddFinancialSummariesAsync(IReadOnlyList<ProjectSummary> projects, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        if (finalAccountsService is null || projects.Count == 0) return projects;
        if (projects.Count > 3)
        {
            var batch = await finalAccountsService.GetBatchSummariesAsync(projects.Select(p => p.Id).ToArray(), cancellationToken);
            if (batch is not null)
            {
                return projects.Select(project => batch.TryGetValue(project.Id, out var account) ? ApplyAccount(project, account) : project).ToList();
            }
        }
        var enriched = new List<ProjectSummary>(projects.Count);
        foreach (var project in projects)
        {
            enriched.Add(await AddFinancialSummaryAsync(project, userId, isAdmin, cancellationToken));
        }

        return enriched;
    }

    private async Task<ProjectSummary> AddFinancialSummaryAsync(ProjectSummary project, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var account = await finalAccountsService!.GetAsync(project.Id, userId, isAdmin, cancellationToken);
        return account is null ? project : ApplyAccount(project, account);
    }

    private static ProjectSummary ApplyAccount(ProjectSummary project, FinalAccounts.Dtos.FinalAccountSummary account) =>
        project with
        {
            TotalWorks = account.TotalWorks,
            TotalPayments = account.TotalPayments,
            CashBalance = account.CashBalance,
            OfficeCashExpectation = account.OfficeCashExpectation,
            OfficeCashBalance = account.OfficeCashBalance,
            TotalConfirmedProjectCash = account.TotalConfirmedProjectCash,
            CashBalanceStatus = account.CashBalanceStatus,
            Sections = account.Sections,
            Currencies = account.Currencies,
            HistoricalFundingBasis = account.HistoricalFundingBasis,
            FinancialWarnings = account.FinancialWarnings,
            HistoricalFundingUnknown = account.HistoricalFundingUnknown,
            TotalIssued = account.TotalWorks,
            TotalReceived = account.TotalIncoming
        };
}
