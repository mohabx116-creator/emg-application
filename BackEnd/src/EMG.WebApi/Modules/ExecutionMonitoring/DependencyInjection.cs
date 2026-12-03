using EMG.Api.Modules.ExecutionMonitoring.Services;

namespace EMG.Api.Modules.ExecutionMonitoring;

public static class DependencyInjection
{
    public static IServiceCollection AddExecutionMonitoringModule(this IServiceCollection services)
    {
        services.AddScoped<IExecutionMonitoringService, ExecutionMonitoringService>();
        return services;
    }
}
