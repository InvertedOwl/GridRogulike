using System;

namespace DevTools
{
    /// <summary>
    /// Makes a static method a developer console command. Its parameters are the command's arguments
    /// (string, int, float, bool or any enum); parameters with defaults are optional. Return a string to
    /// print it, or throw <see cref="DevCommandException"/> to report a mistake.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class DevCommandAttribute : Attribute
    {
        public string Name { get; }
        public string Description { get; }

        public DevCommandAttribute(string name, string description = "")
        {
            Name = name;
            Description = description;
        }
    }

    /// <summary>
    /// Names the list an argument autocompletes from: a static method marked
    /// <see cref="DevSuggestionsAttribute"/> with the same name. Enums and bools complete on their own.
    /// </summary>
    [AttributeUsage(AttributeTargets.Parameter)]
    public sealed class DevSuggestAttribute : Attribute
    {
        public string Source { get; }

        public DevSuggestAttribute(string source)
        {
            Source = source;
        }
    }

    /// <summary>
    /// Marks a static method returning <c>IEnumerable&lt;DevSuggestion&gt;</c> as an autocomplete list,
    /// used by arguments marked <see cref="DevSuggestAttribute"/> with the same name.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class DevSuggestionsAttribute : Attribute
    {
        public string Source { get; }

        public DevSuggestionsAttribute(string source)
        {
            Source = source;
        }
    }

    /// <summary>One autocomplete option: what gets typed, and a grey note shown beside it.</summary>
    public readonly struct DevSuggestion
    {
        public readonly string Value;
        public readonly string Hint;

        public DevSuggestion(string value, string hint = "")
        {
            Value = value ?? "";
            Hint = hint ?? "";
        }
    }

    /// <summary>Thrown by a command to show the player a short error instead of a stack trace.</summary>
    public sealed class DevCommandException : Exception
    {
        public DevCommandException(string message) : base(message)
        {
        }
    }
}
