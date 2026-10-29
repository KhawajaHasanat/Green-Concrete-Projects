using WhatsAppWebhook.Models;

namespace WhatsAppWebhook.Services;

public interface ITicketService
{
    Ticket CreateTicket(
        string phoneNumber,
        string category,
        string department,
        string summary,
        Dictionary<string, string> details,
        string? customerName = null);

    Ticket? GetTicket(string ticketNumber);

    List<Ticket> GetTicketsForPhone(string phoneNumber);

    void UpdateTicketStatus(string ticketNumber, string newStatus);
}
