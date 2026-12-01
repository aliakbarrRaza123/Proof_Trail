using ProofTrail.Models;
namespace ProofTrail.ViewModels;

public record NotificationBellViewModel(int UnreadCount, List<Notification> Items);
