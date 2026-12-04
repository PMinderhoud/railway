using System.Collections.Concurrent;
using System.Net.Mail;
using Railway;

namespace Railway.Samples.Contacts;

/// <summary>A contact as it is stored: any field may be missing or wrong.</summary>
public sealed record Contact(Guid Id, string? FirstName, string? LastName, string? Email);

/// <summary>A contact that passed validation: the type proves the check happened.</summary>
public sealed record ValidContact(Guid Id, string FirstName, string LastName, string Email)
{
    public string FullName => $"{FirstName} {LastName}";
}

/// <summary>What the API returns.</summary>
public sealed record ContactSummary(Guid Id, string FullName, string Email);

/// <summary>What the API accepts to create a contact.</summary>
public sealed record CreateContact(string? FirstName, string? LastName, string? Email);

/// <summary>
/// What the API accepts to change a contact: a field that is left out is Unset and keeps its value, a field sent as
/// null is Set(null) and clears it.
/// </summary>
public sealed record ContactPatch(Optional<string?> FirstName, Optional<string?> LastName, Optional<string?> Email);

/// <summary>The repository owns "not found" and "already exists".</summary>
public interface IContactRepository
{
    Task<Result<Contact>> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result> AddAsync(Contact contact, CancellationToken cancellationToken = default);

    Task<Result> UpdateAsync(Contact contact, CancellationToken cancellationToken = default);
}

public sealed class InMemoryContactRepository : IContactRepository
{
    private readonly ConcurrentDictionary<Guid, Contact> _contacts = new();

    public Task<Result<Contact>> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _contacts.TryGetValue(id, out var contact);
        return Task.FromResult(contact.ToResult(new NotFoundError("Contact", id)));
    }

    public Task<Result> AddAsync(Contact contact, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_contacts.TryAdd(contact.Id, contact)
            ? Result.Success
            : new ConflictError($"Contact {contact.Id} already exists"));
    }

    public Task<Result> UpdateAsync(Contact contact, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_contacts.TryGetValue(contact.Id, out var current) && _contacts.TryUpdate(contact.Id, contact, current)
            ? Result.Success
            : new NotFoundError("Contact", contact.Id));
    }
}

/// <summary>Pure rules: no database, no async, easy to test.</summary>
public static class ContactValidator
{
    public static Result<ValidContact> Validate(Contact contact) =>
        Result.CombineAll(
                Required(contact.FirstName, "firstName", "First name"),
                Required(contact.LastName, "lastName", "Last name"),
                ValidEmail(contact.Email))
            .Map((firstName, lastName, email) =>
                new ValidContact(contact.Id, firstName, lastName, email));

    private static Result<string> Required(string? value, string field, string displayName) =>
        string.IsNullOrWhiteSpace(value)
            ? new ValidationError(field, $"{displayName} is required")
            : value.Trim();

    private static Result<string> ValidEmail(string? value) =>
        MailAddress.TryCreate(value, out var address)
            ? address.Address
            : new ValidationError("email", "Email address is not valid");
}

/// <summary>The service only describes the steps.</summary>
public sealed class ContactService(IContactRepository contacts)
{
    public Task<Result<ContactSummary>> GetSummaryAsync(Guid id, CancellationToken cancellationToken = default) =>
        contacts.FindAsync(id, cancellationToken)
            .Bind(ContactValidator.Validate)
            .Map(contact => new ContactSummary(contact.Id, contact.FullName, contact.Email));

    public Task<Result<ContactSummary>> CreateAsync(CreateContact command, CancellationToken cancellationToken = default)
    {
        var contact = new Contact(Guid.NewGuid(), command.FirstName, command.LastName, command.Email);

        return ContactValidator.Validate(contact)
            .BindAsync(valid => contacts.AddAsync(contact, cancellationToken)
                .Map(() => new ContactSummary(valid.Id, valid.FullName, valid.Email)));
    }

    /// <summary>
    /// A PATCH: each field that was left out keeps its current value, then the whole contact is checked by the same rules
    /// as a new one. Clearing the first name, by sending null, therefore fails with "First name is required".
    /// </summary>
    public Task<Result<ContactSummary>> UpdateAsync(Guid id, ContactPatch patch, CancellationToken cancellationToken = default) =>
        contacts.FindAsync(id, cancellationToken)
            .Map(current => current with
            {
                FirstName = patch.FirstName.ValueOr(current.FirstName),
                LastName = patch.LastName.ValueOr(current.LastName),
                Email = patch.Email.ValueOr(current.Email),
            })
            .Bind(ContactValidator.Validate)
            .CheckAsync(valid => contacts.UpdateAsync(new Contact(valid.Id, valid.FirstName, valid.LastName, valid.Email), cancellationToken))
            .Map(valid => new ContactSummary(valid.Id, valid.FullName, valid.Email));
}
