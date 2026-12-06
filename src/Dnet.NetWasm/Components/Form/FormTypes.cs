namespace Dnet.NetWasm.Components.Form
{
    /// <summary>The field background appearance. Fill is the default; Standard and Legacy use a transparent background.</summary>
    public enum FormAppearance
    {
        /// <summary>Filled background.</summary>
        Fill = 1,
        /// <summary>Transparent background with an outline.</summary>
        Standard = 2,
        /// <summary>Transparent background (kept for compatibility).</summary>
        Legacy = 3,
    }

    /// <summary>When a floating label rises (kept for compatibility with Dnet.Blazor).</summary>
    public enum FormFloatLabel
    {
        /// <summary>Always raised.</summary>
        Always = 1,
        /// <summary>Raised as the user types.</summary>
        AsUserTypes = 2,
        /// <summary>Never raised.</summary>
        Never = 3,
    }

    /// <summary>The state of the asynchronous validation of a field, which a form field shows under it.</summary>
    public enum FieldValidationState
    {
        /// <summary>No asynchronous validator is checking the field, and the last one finished.</summary>
        None,
        /// <summary>An asynchronous validator is checking the field.</summary>
        Pending,
        /// <summary>The last asynchronous validation of the field could not finish: it threw.</summary>
        Faulted,
    }

    /// <summary>The kind of native input a <see cref="DnetInputDate{TValue}"/> renders (ASP.NET Core's <c>InputDateType</c>).</summary>
    public enum InputDateType
    {
        /// <summary><c>type="date"</c>, <c>yyyy-MM-dd</c>.</summary>
        Date,
        /// <summary><c>type="datetime-local"</c>, <c>yyyy-MM-ddTHH:mm:ss</c>.</summary>
        DateTimeLocal,
        /// <summary><c>type="month"</c>, <c>yyyy-MM</c>.</summary>
        Month,
        /// <summary><c>type="time"</c>, <c>HH:mm:ss</c>.</summary>
        Time,
    }
}
