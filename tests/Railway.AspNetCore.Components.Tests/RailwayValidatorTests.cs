using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Railway.AspNetCore.Components.Tests;

public sealed class RailwayValidatorTests : IDisposable
{
    private readonly BunitContext _context = new();

    public void Dispose() => _context.Dispose();

    private IRenderedComponent<ContactForm> Render(
        Func<string, string?>? fieldName = null,
        Func<Error, string>? message = null) =>
        _context.Render<ContactForm>(p => p
            .Add(f => f.FieldName, fieldName)
            .Add(f => f.Message, message));

    private static Task Show(IRenderedComponent<ContactForm> form, Error error) =>
        form.InvokeAsync(() => form.Instance.Validator.Show(error));

    // .NET 11 also renders an empty, hidden element for each ValidationMessage, for client-side validation.
    private static string[] Messages(IRenderedComponent<ContactForm> form, string id) =>
        [.. form.Find($"#{id}").QuerySelectorAll(".validation-message").Select(e => e.TextContent).Where(text => text.Length > 0)];

    [Fact]
    public async Task A_validation_field_shows_under_the_input_of_the_same_name()
    {
        var form = Render();

        await Show(form, new ValidationError(new Dictionary<string, string[]>
        {
            ["email"] = ["Email address is not valid", "Email is taken"],
            ["name"] = ["Name is too short"],
        }));

        Assert.Equal(["Email address is not valid", "Email is taken"], Messages(form, "email-messages"));
        Assert.Equal(["Name is too short"], Messages(form, "name-messages"));
        Assert.Empty(Messages(form, "form-messages"));
    }

    [Theory]
    [InlineData("address.city")]
    [InlineData("items[0]")]
    [InlineData("")]
    [InlineData("first-name")]
    public async Task A_name_that_is_not_a_plain_identifier_shows_for_the_whole_form(string field)
    {
        var form = Render();

        await Show(form, new ValidationError(field, "City is required"));

        Assert.Equal(["City is required"], Messages(form, "form-messages"));
        Assert.Empty(Messages(form, "name-messages"));
    }

    [Fact]
    public async Task Another_error_shows_its_message_for_the_whole_form()
    {
        var form = Render();

        await Show(form, new ConflictError("Someone else changed this contact"));

        Assert.Equal(["Someone else changed this contact"], Messages(form, "form-messages"));
    }

    [Fact]
    public async Task A_validation_error_without_fields_shows_its_message_for_the_whole_form()
    {
        var form = Render();

        await Show(form, new ValidationError(new Dictionary<string, string[]>(), "The contact is invalid"));

        Assert.Equal(["The contact is invalid"], Messages(form, "form-messages"));
    }

    [Fact]
    public async Task An_unexpected_error_hides_its_internal_message()
    {
        var form = Render();

        await Show(form, new UnexpectedError(new InvalidOperationException("secret"), "Connection string secret is wrong"));

        Assert.Equal(["Something went wrong"], Messages(form, "form-messages"));
    }

    [Fact]
    public async Task An_aggregate_error_shows_each_error_where_it_belongs()
    {
        var form = Render();

        await Show(form, new AggregateError([
            new ValidationError("email", "Email address is not valid"),
            new UnavailableError(),
        ]));

        Assert.Equal(["Email address is not valid"], Messages(form, "email-messages"));
        Assert.Equal(["The service is temporarily unavailable"], Messages(form, "form-messages"));
    }

    [Fact]
    public async Task Showing_an_error_replaces_the_one_shown_before()
    {
        var form = Render();
        await Show(form, new ValidationError("email", "Email address is not valid"));

        await Show(form, new ConflictError());

        Assert.Empty(Messages(form, "email-messages"));
        Assert.Equal(["The resource was changed by someone else"], Messages(form, "form-messages"));
    }

    [Fact]
    public async Task Changing_a_field_removes_only_that_fields_message()
    {
        var form = Render();
        await Show(form, new AggregateError([
            new ValidationError(new Dictionary<string, string[]> { ["email"] = ["Email is taken"], ["name"] = ["Name is too short"] }),
            new ConflictError(),
        ]));

        form.Find("#email").Change("grace@example.com");

        Assert.Empty(Messages(form, "email-messages"));
        Assert.Equal(["Name is too short"], Messages(form, "name-messages"));
        Assert.Equal(["The resource was changed by someone else"], Messages(form, "form-messages"));
    }

    [Fact]
    public async Task Submitting_again_removes_every_server_message_so_the_form_is_valid()
    {
        var form = Render();
        await Show(form, new AggregateError([new ValidationError("email", "Email is taken"), new ConflictError()]));

        form.Find("form").Submit();

        Assert.Equal(1, form.Instance.Submitted);
        Assert.Empty(Messages(form, "all-messages"));
    }

    [Fact]
    public async Task Clear_leaves_the_messages_of_other_validators()
    {
        var form = Render();
        form.Find("#name").Change("");
        await Show(form, new ValidationError("email", "Email is taken"));

        await form.InvokeAsync(form.Instance.Validator.Clear);

        Assert.Empty(Messages(form, "email-messages"));
        Assert.Equal(["Name is required"], Messages(form, "name-messages"));
    }

    [Fact]
    public async Task A_data_annotations_error_still_blocks_the_submit()
    {
        var form = Render();
        await Show(form, new ValidationError("email", "Email is taken"));
        form.Find("#name").Change("");

        form.Find("form").Submit();

        Assert.Equal(0, form.Instance.Submitted);
        Assert.Equal(["Name is required"], Messages(form, "name-messages"));
        Assert.Empty(Messages(form, "email-messages"));
    }

    [Fact]
    public async Task FieldName_maps_a_name_the_model_calls_differently()
    {
        var form = Render(fieldName: field => field == "emailAddress" ? "Email" : RailwayValidator.DefaultFieldName(field));

        await Show(form, new ValidationError(new Dictionary<string, string[]> { ["emailAddress"] = ["Email is taken"], ["name"] = ["Too short"] }));

        Assert.Equal(["Email is taken"], Messages(form, "email-messages"));
        Assert.Equal(["Too short"], Messages(form, "name-messages"));
    }

    [Fact]
    public async Task FieldName_can_send_a_field_the_model_does_not_have_to_the_whole_form()
    {
        var form = Render(fieldName: field => field == "phone" ? null : RailwayValidator.DefaultFieldName(field));

        await Show(form, new ValidationError("phone", "Phone number is not valid"));

        Assert.Equal(["Phone number is not valid"], Messages(form, "form-messages"));
    }

    [Fact]
    public async Task Message_changes_the_message_for_the_whole_form()
    {
        var form = Render(message: error => error.IsTransient ? "Please try again later" : RailwayValidator.DefaultMessage(error));

        await Show(form, new AggregateError([new UnavailableError(), new ConflictError("Changed by someone else")]));

        Assert.Equal(["Please try again later", "Changed by someone else"], Messages(form, "form-messages"));
    }

    [Fact]
    public async Task Message_changes_the_message_of_a_validation_error_without_fields()
    {
        var form = Render(message: _ => "Please check the contact");

        await Show(form, new ValidationError(new Dictionary<string, string[]>(), "The contact is invalid"));

        Assert.Equal(["Please check the contact"], Messages(form, "form-messages"));
    }

    [Fact]
    public void Outside_an_EditForm_it_throws()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => _context.Render<RailwayValidator>());

        Assert.Contains("EditContext", exception.Message);
    }

    [Fact]
    public void Show_before_it_is_rendered_throws()
    {
        var validator = new RailwayValidator();

        Assert.Throws<InvalidOperationException>(() => validator.Show(new ConflictError()));
    }

    [Fact]
    public async Task A_new_EditContext_takes_over_the_messages()
    {
        var first = new EditContext(new ContactForm.ContactModel());
        var second = new EditContext(new ContactForm.ContactModel());
        var validator = _context.Render<CascadingValue<EditContext>>(p => p
            .Add(c => c.Value, first)
            .AddChildContent<RailwayValidator>());
        var instance = validator.FindComponent<RailwayValidator>().Instance;
        await validator.InvokeAsync(() => instance.Show(new ConflictError()));

        validator.Render(p => p.Add(c => c.Value, second).AddChildContent<RailwayValidator>());

        Assert.Same(instance, validator.FindComponent<RailwayValidator>().Instance);

        Assert.Empty(first.GetValidationMessages());
        await validator.InvokeAsync(() => instance.Show(new ConflictError()));
        Assert.Single(second.GetValidationMessages());
        Assert.Empty(first.GetValidationMessages());
    }

    [Fact]
    public async Task Disposing_removes_its_messages()
    {
        var editContext = new EditContext(new ContactForm.ContactModel());
        var host = _context.Render<CascadingValue<EditContext>>(p => p
            .Add(c => c.Value, editContext)
            .AddChildContent<RailwayValidator>());
        var instance = host.FindComponent<RailwayValidator>().Instance;
        await host.InvokeAsync(() => instance.Show(new ValidationError("email", "Email is taken")));

        await host.InvokeAsync(instance.Dispose);

        Assert.Empty(editContext.GetValidationMessages());
    }

    [Theory]
    [InlineData("email", "Email")]
    [InlineData("firstName", "FirstName")]
    [InlineData("Email", "Email")]
    [InlineData("_id", "_id")]
    [InlineData("line2", "Line2")]
    [InlineData("address.city", null)]
    [InlineData("items[0]", null)]
    [InlineData("2fa", null)]
    [InlineData("", null)]
    public void DefaultFieldName_turns_a_plain_identifier_into_PascalCase(string field, string? expected) =>
        Assert.Equal(expected, RailwayValidator.DefaultFieldName(field));
}
