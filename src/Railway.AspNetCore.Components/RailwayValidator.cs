using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Railway.AspNetCore.Components;

/// <summary>
/// Shows an <see cref="Error"/> in an <c>EditForm</c>. Place it inside the form, next to
/// <c>DataAnnotationsValidator</c>, keep a reference with <c>@ref</c>, and call <see cref="Show"/> when a call fails.
/// </summary>
/// <remarks>
/// <para>
/// Each field of a <see cref="ValidationError"/> goes to the model property of the same name in PascalCase, so
/// <c>"email"</c> becomes <c>Email</c> and <c>&lt;ValidationMessage For="() =&gt; model.Email" /&gt;</c> shows it. A name
/// that is not a plain identifier, such as <c>"address.city"</c> or <c>"items[0]"</c>, and every other error, become
/// a message for the whole form, which <c>&lt;ValidationSummary /&gt;</c> shows.
/// </para>
/// <para>
/// A message for a field disappears when that field changes, and all messages disappear when the form is submitted
/// again, so a stale server message never blocks the next submit. The component uses no reflection, so it adds no
/// trim or AOT warnings of its own.
/// </para>
/// </remarks>
public sealed class RailwayValidator : ComponentBase, IDisposable
{
    private EditContext? _editContext;
    private ValidationMessageStore? _messages;
    private readonly HashSet<FieldIdentifier> _fields = [];

    [CascadingParameter]
    private EditContext? CurrentEditContext { get; set; }

    /// <summary>
    /// Turns a field name from a <see cref="ValidationError"/> into the name of a property on the form's model, or
    /// into <see langword="null"/> to show the message for the whole form. Use it for a name the model calls
    /// differently, or one it does not have. Without it, a plain identifier gets its first letter in upper case and
    /// any other name gives <see langword="null"/>; <see cref="DefaultFieldName"/> does that, so you can fall back to it.
    /// </summary>
    [Parameter]
    public Func<string, string?>? FieldName { get; set; }

    /// <summary>
    /// The message to show for an error that does not belong to a field, for instance to translate it. Without it,
    /// <see cref="DefaultMessage"/> gives the error's own message, except for an <see cref="UnexpectedError"/>.
    /// </summary>
    [Parameter]
    public Func<Error, string>? Message { get; set; }

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        if (CurrentEditContext is null)
        {
            throw new InvalidOperationException(
                $"{nameof(RailwayValidator)} requires a cascading parameter of type {nameof(EditContext)}. " +
                $"Use it inside an EditForm.");
        }

        if (CurrentEditContext != _editContext)
        {
            Detach();
            _editContext = CurrentEditContext;
            _messages = new ValidationMessageStore(_editContext);
            _editContext.OnFieldChanged += OnFieldChanged;
            _editContext.OnValidationRequested += OnValidationRequested;
        }
    }

    /// <summary>
    /// Shows <paramref name="error"/> in the form, in place of what an earlier call showed. Call it from the form's
    /// event handlers, such as <c>OnValidSubmit</c>.
    /// </summary>
    /// <param name="error">The error, such as the one an API call through <c>Railway.Http</c> returned.</param>
    /// <exception cref="InvalidOperationException">The component has not been rendered inside an <c>EditForm</c> yet.</exception>
    public void Show(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (_editContext is null || _messages is null)
            throw new InvalidOperationException($"{nameof(RailwayValidator)} can show an error only once it is rendered inside an EditForm.");

        _messages.Clear();
        _fields.Clear();
        Add(_editContext, _messages, error);
        _editContext.NotifyValidationStateChanged();
    }

    /// <summary>Removes every message this component shows. The messages of other validators stay.</summary>
    public void Clear()
    {
        if (_editContext is null || _messages is null || _fields.Count == 0)
            return;

        _messages.Clear();
        _fields.Clear();
        _editContext.NotifyValidationStateChanged();
    }

    /// <summary>
    /// The mapping used without <see cref="FieldName"/>: <c>"email"</c> gives <c>"Email"</c>, and a name that is not a
    /// plain C# identifier, such as an empty name, <c>"address.city"</c> or <c>"items[0]"</c>, gives <see langword="null"/>.
    /// </summary>
    /// <param name="field">The field name from a <see cref="ValidationError"/>.</param>
    public static string? DefaultFieldName(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (field.Length == 0 || !(char.IsLetter(field[0]) || field[0] == '_'))
            return null;
        foreach (char c in field)
        {
            if (!(char.IsLetterOrDigit(c) || c == '_'))
                return null;
        }

        return char.IsUpper(field[0]) ? field : char.ToUpperInvariant(field[0]) + field[1..];
    }

    /// <summary>
    /// The message used without <see cref="Message"/>: the error's own message, or "Something went wrong" for an
    /// <see cref="UnexpectedError"/>, whose message is meant for logs only.
    /// </summary>
    /// <param name="error">An error that does not belong to a field.</param>
    public static string DefaultMessage(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error is UnexpectedError ? "Something went wrong" : error.Message;
    }

    private void Add(EditContext editContext, ValidationMessageStore messages, Error error)
    {
        switch (error)
        {
            case AggregateError aggregate:
                foreach (var inner in aggregate.Errors)
                    Add(editContext, messages, inner);
                break;

            case ValidationError { Fields.Count: > 0 } validation:
                foreach (var (field, fieldMessages) in validation.Fields)
                {
                    string? property = (FieldName ?? DefaultFieldName)(field);
                    var identifier = string.IsNullOrEmpty(property)
                        ? new FieldIdentifier(editContext.Model, string.Empty)
                        : new FieldIdentifier(editContext.Model, property);
                    messages.Add(identifier, fieldMessages);
                    _fields.Add(identifier);
                }
                break;

            default:
                var model = new FieldIdentifier(editContext.Model, string.Empty);
                messages.Add(model, (Message ?? DefaultMessage)(error));
                _fields.Add(model);
                break;
        }
    }

    private void OnFieldChanged(object? sender, FieldChangedEventArgs e)
    {
        if (_messages is null || !_fields.Remove(e.FieldIdentifier))
            return;

        _messages.Clear(e.FieldIdentifier);
        _editContext?.NotifyValidationStateChanged();
    }

    // EditForm asks for validation on every submit, before it decides whether the form is valid: clearing here
    // keeps the server's messages from the last attempt from blocking this one.
    private void OnValidationRequested(object? sender, ValidationRequestedEventArgs e) => Clear();

    private void Detach()
    {
        if (_editContext is null)
            return;

        Clear();
        _editContext.OnFieldChanged -= OnFieldChanged;
        _editContext.OnValidationRequested -= OnValidationRequested;
        _editContext = null;
        _messages = null;
    }

    /// <summary>Removes this component's messages and stops listening to the form.</summary>
    public void Dispose() => Detach();
}
