using InfoJoy.Api.Data;
using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace InfoJoy.Api.Controllers;

[ApiController]
[Route("")]
[Authorize]
public class NotificationController : ControllerBase
{
    private readonly InfoJoyContext _db;

    public NotificationController(InfoJoyContext db) => _db = db;

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    private string TenantId => User.FindFirstValue("tenantId") ?? "";

    public record MarkAsReadRequest(Guid NotificationId);

    [HttpGet, Route("GetNotifications")]
    public async Task<IActionResult> GetNotifications([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(1, page);

        var total = await _db.Notifications.CountAsync(n => n.UserId == UserId);
        var notifications = await _db.Notifications.AsNoTracking()
            .Where(n => n.UserId == UserId)
            .OrderByDescending(n => n.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new {
                n.Id, n.Title, n.Message, n.Type, n.IsRead, n.ActionUrl, n.CreatedOnUtc
            })
            .ToListAsync();

        return Ok(new { Notifications = notifications, Total = total, Page = page, PageSize = pageSize });
    }

    [HttpGet, Route("GetUnreadCount")]
    public async Task<IActionResult> GetUnreadCount()
    {
        var count = await _db.Notifications.CountAsync(n => n.UserId == UserId && !n.IsRead);
        return Ok(new { Count = count });
    }

    [HttpPost, Route("MarkAsRead")]
    public async Task<IActionResult> MarkAsRead([FromBody] MarkAsReadRequest req)
    {
        var notification = await _db.Notifications.FindAsync(req.NotificationId);
        if (notification == null || notification.UserId != UserId)
            return NotFound(new { message = "Notification not found." });

        notification.IsRead = true;
        await _db.SaveChangesAsync();

        return Ok(new { message = "Marked as read." });
    }

    [HttpPost, Route("MarkAllRead")]
    public async Task<IActionResult> MarkAllRead()
    {
        var unread = await _db.Notifications
            .Where(n => n.UserId == UserId && !n.IsRead)
            .ToListAsync();

        foreach (var n in unread) n.IsRead = true;
        await _db.SaveChangesAsync();

        return Ok(new { message = $"{unread.Count} notifications marked as read." });
    }

    // Internal helper — called by other services to create notifications
    public static async Task CreateAsync(InfoJoyContext db, string userId, string tenantId,
        string title, string message, string type = "Info", string? actionUrl = null)
    {
        db.Notifications.Add(new Notification
        {
            Title = title,
            Message = message,
            Type = type,
            UserId = userId,
            TenantId = tenantId,
            ActionUrl = actionUrl
        });
        await db.SaveChangesAsync();
    }
}
