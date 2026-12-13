using Microsoft.EntityFrameworkCore;
using WorkNest.Application.Abstractions;
using WorkNest.Infrastructure.Persistence;

namespace WorkNest.Infrastructure.Email;

/// <summary>A message captured by the development mailbox.</summary>
public class DevEmail
{
    public Guid Id { get; set; }
    public string To { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Local email sink: stores messages in the database instead of sending them. A real provider
/// replaces this class through configuration only (ADR 0007). Exposed over HTTP in Development only.
/// </summary>
public sealed class DevMailboxEmailSender(AppDbContext db, TimeProvider clock) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        db.DevEmails.Add(new DevEmail
        {
            Id = Guid.NewGuid(),
            To = to,
            Subject = subject,
            Body = body,
            CreatedAt = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync(ct);
    }
}

public static class DevMailboxQueries
{
    public static Task<List<DevEmail>> LatestAsync(this AppDbContext db, string? to, int take, CancellationToken ct) =>
        db.DevEmails.AsNoTracking()
            .Where(e => to == null || e.To == to)
            .OrderByDescending(e => e.CreatedAt)
            .Take(take)
            .ToListAsync(ct);
}
