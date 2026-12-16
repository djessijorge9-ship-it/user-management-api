using System.Net.Mail;

namespace UserManagementAPI.Models;

public sealed record User(int Id, string Name, string Email);

// The wire format never accepts an ID as the authority for an update.
public sealed record UserInput(string? Name, string? Email)
{
    public string? Validate(out string name, out string email)
    {
        name = Name?.Trim() ?? "";
        email = Email?.Trim() ?? "";
        if (name.Length is < 1 or > 80 || name.Any(char.IsControl))
            return "Enter a name of 1 to 80 characters.";

        if (email.Length is < 5 or > 254 || email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
            || !MailAddress.TryCreate(email, out var address)
            || address.Address != email || address.User.Length > 64
            || address.User.StartsWith('.') || address.User.EndsWith('.') || address.User.Contains("..")
            || !address.Host.Contains('.') || address.Host.EndsWith('.')
            || Uri.CheckHostName(address.Host) != UriHostNameType.Dns)
            return "Enter a valid email address with a dotted domain.";
        return null;
    }
}
