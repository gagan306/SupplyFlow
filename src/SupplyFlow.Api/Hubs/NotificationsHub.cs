using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace SupplyFlow.Api.Hubs;

[Authorize]
public sealed class NotificationsHub : Hub
{
    public static string UserGroup(long userId) => $"user:{userId}";
    public static string ConversationGroup(long conversationId) => $"conversation:{conversationId}";

    public override async Task OnConnectedAsync()
    {
        var idClaim = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (long.TryParse(idClaim, out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
        }
        await base.OnConnectedAsync();
    }

    public Task JoinConversation(long conversationId) =>
        Groups.AddToGroupAsync(Context.ConnectionId, ConversationGroup(conversationId));
}
