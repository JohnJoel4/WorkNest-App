using Microsoft.Extensions.DependencyInjection;
using WorkNest.Application.Billing;
using WorkNest.Application.Tenancy;
using WorkNest.Application.Work;

namespace WorkNest.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<WorkspaceAccess>();
        services.AddScoped<WorkspaceService>();
        services.AddScoped<MemberService>();
        services.AddScoped<InvitationService>();
        services.AddScoped<TeamService>();
        services.AddScoped<ProjectService>();
        services.AddScoped<WorkItemService>();
        services.AddScoped<CommentService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<EntitlementService>();
        services.AddScoped<BillingService>();
        services.AddScoped<StripeWebhookService>();
        return services;
    }
}
