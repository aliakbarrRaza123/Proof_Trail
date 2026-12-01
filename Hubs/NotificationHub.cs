using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
namespace ProofTrail.Hubs;

// Clients can listen only; no browser method can broadcast or choose recipients.
[Authorize]
public sealed class NotificationHub : Hub { }
