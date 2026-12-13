using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WorkNest.Domain.Tenancy;
using WorkNest.Domain.Work;
using WorkNest.Infrastructure.Identity;
using WorkNest.Infrastructure.Persistence;
using WorkNest.Infrastructure.Tenancy;

namespace WorkNest.Api;

/// <summary>
/// Development-only sample data so the app can be explored right after start. Enabled by Seed:Demo, which is
/// set only in appsettings.Development.json, and refused in any other environment. Idempotent.
/// </summary>
internal sealed class DemoSeeder(IServiceProvider services, IHostEnvironment env, ILogger<DemoSeeder> logger) : IHostedService
{
    public const string Password = "Demo-Password-123";
    public const string OwnerEmail = "demo@worknest.test";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!env.IsDevelopment())
        {
            return;
        }

        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        if (await users.FindByEmailAsync(OwnerEmail) is not null)
        {
            return;
        }

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantContext>();
        var now = DateTimeOffset.UtcNow;

        async Task<AppUser> UserAsync(string email, string name, string title)
        {
            var user = new AppUser { Id = Guid.NewGuid(), UserName = email, Email = email, EmailConfirmed = true, DisplayName = name, JobTitle = title, CreatedAt = now };
            var result = await users.CreateAsync(user, Password);
            return result.Succeeded ? user : throw new InvalidOperationException("Demo user creation failed: " + string.Join("; ", result.Errors.Select(e => e.Code)));
        }

        var dana = await UserAsync(OwnerEmail, "Dana Demo", "Engineering Manager");
        var alex = await UserAsync("alex@worknest.test", "Alex Rivera", "Developer");
        var sam = await UserAsync("sam@worknest.test", "Sam Okafor", "Designer");
        var guest = await UserAsync("guest@worknest.test", "Gale Guest", "Client");

        var ws = new Workspace { Id = Guid.NewGuid(), Name = "Acme Demo", Slug = "acme-demo", CreatedByUserId = dana.Id, CreatedAt = now.AddDays(-20) };
        db.Workspaces.Add(ws);
        await db.SaveChangesAsync(cancellationToken);
        tenant.Set(ws.Id, WorkspaceRole.Owner);

        foreach (var (user, role) in new[] { (dana, WorkspaceRole.Owner), (alex, WorkspaceRole.Member), (sam, WorkspaceRole.Member), (guest, WorkspaceRole.Guest) })
        {
            db.Memberships.Add(new Membership { Id = Guid.NewGuid(), WorkspaceId = ws.Id, UserId = user.Id, Role = role, CreatedAt = now.AddDays(-20) });
        }

        var team = new Team { Id = Guid.NewGuid(), WorkspaceId = ws.Id, Name = "Product", Description = "Builds the product", CreatedAt = now.AddDays(-19) };
        db.Teams.Add(team);
        foreach (var u in new[] { dana, alex, sam })
        {
            db.TeamMembers.Add(new TeamMember { TeamId = team.Id, UserId = u.Id, WorkspaceId = ws.Id, CreatedAt = now.AddDays(-19) });
        }

        var web = new Project { Id = Guid.NewGuid(), WorkspaceId = ws.Id, Key = "WEB", Name = "Website relaunch", Description = "New marketing site and sign-up flow", Status = ProjectStatus.Active, CreatedBy = dana.Id, CreatedAt = now.AddDays(-18) };
        var api = new Project { Id = Guid.NewGuid(), WorkspaceId = ws.Id, Key = "API", Name = "Public API", Description = "Partner-facing REST API", Status = ProjectStatus.Active, CreatedBy = dana.Id, CreatedAt = now.AddDays(-15) };
        db.Projects.AddRange(web, api);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var items = new List<WorkItem>();
        WorkItem Add(Project p, WorkItemType type, string title, WorkItemStatus status, Priority prio, AppUser? assignee, int? dueInDays, int createdDaysAgo, int? doneDaysAgo = null, WorkItem? parent = null)
        {
            var number = p.NextNumber++;
            var created = now.AddDays(-createdDaysAgo);
            var item = new WorkItem
            {
                Id = Guid.NewGuid(), WorkspaceId = ws.Id, ProjectId = p.Id, Number = number, Type = type, Title = title, Status = status, Priority = prio,
                AssigneeId = assignee?.Id, ReporterId = dana.Id, ParentId = parent?.Id, DueDate = dueInDays is { } d ? today.AddDays(d) : null,
                CreatedAt = created, UpdatedAt = created, CompletedAt = doneDaysAgo is { } done ? now.AddDays(-done) : null,
            };
            items.Add(item);
            db.WorkItems.Add(item);
            db.Activity.Add(new ActivityEntry { Id = Guid.NewGuid(), WorkspaceId = ws.Id, ProjectId = p.Id, WorkItemId = item.Id, ActorId = dana.Id, Kind = "created", Detail = $"{p.Key}-{number}", CreatedAt = created });
            return item;
        }

        var home = Add(web, WorkItemType.Story, "Design the new home page", WorkItemStatus.InProgress, Priority.High, sam, 3, 14);
        Add(web, WorkItemType.Task, "Hero section artwork", WorkItemStatus.Done, Priority.Medium, sam, null, 12, 2, home);
        Add(web, WorkItemType.Task, "Pricing table copy", WorkItemStatus.Todo, Priority.Medium, sam, 5, 12, null, home);
        Add(web, WorkItemType.Bug, "Contact form submits twice on slow networks", WorkItemStatus.InReview, Priority.Urgent, alex, -2, 10);
        Add(web, WorkItemType.Task, "Migrate blog posts", WorkItemStatus.Todo, Priority.Low, null, 14, 9);
        Add(web, WorkItemType.Task, "Set up analytics", WorkItemStatus.Done, Priority.Medium, alex, null, 16, 6);
        Add(web, WorkItemType.Story, "Accessibility audit", WorkItemStatus.Todo, Priority.High, null, -1, 8);
        var auth = Add(api, WorkItemType.Story, "API key authentication", WorkItemStatus.InProgress, Priority.Urgent, alex, 2, 13);
        Add(api, WorkItemType.Task, "Key rotation endpoint", WorkItemStatus.Todo, Priority.High, alex, 6, 11, null, auth);
        Add(api, WorkItemType.Bug, "Pagination returns duplicate rows", WorkItemStatus.InProgress, Priority.High, alex, 1, 7);
        Add(api, WorkItemType.Task, "Write OpenAPI examples", WorkItemStatus.Todo, Priority.Low, sam, 10, 6);
        Add(api, WorkItemType.Task, "Rate limit headers", WorkItemStatus.Done, Priority.Medium, alex, null, 9, 1);
        Add(api, WorkItemType.Task, "Webhook retries", WorkItemStatus.Done, Priority.Medium, alex, null, 8, 4);
        Add(api, WorkItemType.Story, "Sandbox environment for partners", WorkItemStatus.Todo, Priority.Medium, null, 20, 3);

        var bug = items.First(i => i.Title.StartsWith("Contact form", StringComparison.Ordinal));
        db.Comments.Add(new Comment { Id = Guid.NewGuid(), WorkspaceId = ws.Id, WorkItemId = bug.Id, AuthorId = alex.Id, Body = "Reproduced with throttling. The submit button is not disabled while the request is pending.", CreatedAt = now.AddDays(-3) });
        db.Comments.Add(new Comment { Id = Guid.NewGuid(), WorkspaceId = ws.Id, WorkItemId = bug.Id, AuthorId = dana.Id, Body = "Thanks. Please add a regression test before merging.", CreatedAt = now.AddDays(-2) });
        db.Notifications.Add(new Notification { Id = Guid.NewGuid(), WorkspaceId = ws.Id, UserId = dana.Id, ActorId = alex.Id, WorkItemId = bug.Id, Kind = "commented", Message = $"WEB-{bug.Number} has a new comment from Alex Rivera: Contact form submits twice on slow networks", CreatedAt = now.AddDays(-3) });
        db.Notifications.Add(new Notification { Id = Guid.NewGuid(), WorkspaceId = ws.Id, UserId = alex.Id, ActorId = dana.Id, WorkItemId = auth.Id, Kind = "assigned", Message = $"API-{auth.Number} was assigned to you: API key authentication", CreatedAt = now.AddDays(-13) });

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded the Acme Demo workspace for the development demo user.");
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
