using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace DevTools
{
    public sealed class DevCommand
    {
        public string Name { get; }
        public string Description { get; }
        public MethodInfo Method { get; }
        public ParameterInfo[] Parameters { get; }

        public DevCommand(string name, string description, MethodInfo method)
        {
            Name = name;
            Description = description ?? "";
            Method = method;
            Parameters = method.GetParameters();
        }

        // The arguments as "<card> [count=1]".
        public string ArgumentsLabel => string.Join(" ", Parameters.Select(parameter =>
            parameter.HasDefaultValue
                ? $"[{parameter.Name}={parameter.DefaultValue}]"
                : $"<{parameter.Name}>"));

        public string Usage => Parameters.Length == 0 ? Name : Name + " " + ArgumentsLabel;
    }

    /// <summary>A word typed in the console, and where it starts (at its opening quote, if quoted).</summary>
    public readonly struct DevToken
    {
        public readonly string Text;
        public readonly int Start;
        public readonly bool Closed;

        public DevToken(string text, int start, bool closed)
        {
            Text = text;
            Start = start;
            Closed = closed;
        }
    }

    /// <summary>
    /// Finds every [DevCommand] method, runs typed lines, and works out autocomplete options.
    /// Words are split on spaces; put a name with spaces in "double quotes".
    /// </summary>
    public static class DevCommandRegistry
    {
        private const int MaxSuggestions = 8;

        private static Dictionary<string, DevCommand> _commands;
        private static Dictionary<string, MethodInfo> _suggestionSources;

        public static IEnumerable<DevCommand> Commands
        {
            get
            {
                EnsureLoaded();
                return _commands.Values.OrderBy(command => command.Name, StringComparer.OrdinalIgnoreCase);
            }
        }

        public static bool TryGetCommand(string name, out DevCommand command)
        {
            EnsureLoaded();
            return _commands.TryGetValue(name ?? "", out command);
        }

        private static void EnsureLoaded()
        {
            if (_commands != null)
                return;

            _commands = new Dictionary<string, DevCommand>(StringComparer.OrdinalIgnoreCase);
            _suggestionSources = new Dictionary<string, MethodInfo>(StringComparer.OrdinalIgnoreCase);

            Type[] types;
            try
            {
                types = typeof(DevCommandRegistry).Assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types.Where(type => type != null).ToArray();
            }

            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (Type type in types)
            {
                foreach (MethodInfo method in type.GetMethods(flags))
                {
                    DevCommandAttribute command = method.GetCustomAttribute<DevCommandAttribute>();
                    if (command != null && !string.IsNullOrWhiteSpace(command.Name))
                    {
                        if (_commands.ContainsKey(command.Name))
                            Debug.LogError($"Two dev commands are named '{command.Name}'. Skipping {type.FullName}.{method.Name}.");
                        else
                            _commands[command.Name] = new DevCommand(command.Name, command.Description, method);
                    }

                    DevSuggestionsAttribute source = method.GetCustomAttribute<DevSuggestionsAttribute>();
                    if (source != null && !string.IsNullOrWhiteSpace(source.Source))
                        _suggestionSources[source.Source] = method;
                }
            }
        }

        // ---------- Running ----------

        /// <summary>Runs a typed line. Returns what to print; <paramref name="failed"/> says if it's an error.</summary>
        public static string Execute(string line, out bool failed)
        {
            failed = true;
            List<DevToken> tokens = Tokenize(line ?? "");
            if (tokens.Count == 0)
            {
                failed = false;
                return "";
            }

            if (!TryGetCommand(tokens[0].Text, out DevCommand command))
                return $"Unknown command '{tokens[0].Text}'. Type help to list commands.";

            ParameterInfo[] parameters = command.Parameters;
            int given = tokens.Count - 1;
            if (given > parameters.Length)
                return $"Too many arguments. Usage: {command.Usage}  (put names with spaces in \"quotes\")";

            object[] arguments = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                if (i < given)
                {
                    if (!TryConvert(tokens[i + 1].Text, parameters[i].ParameterType, out arguments[i]))
                    {
                        return $"'{tokens[i + 1].Text}' isn't a valid {TypeLabel(parameters[i].ParameterType)} for " +
                               $"{parameters[i].Name}. Usage: {command.Usage}";
                    }
                }
                else if (parameters[i].HasDefaultValue)
                {
                    arguments[i] = parameters[i].DefaultValue;
                }
                else
                {
                    return $"Missing {parameters[i].Name}. Usage: {command.Usage}";
                }
            }

            try
            {
                object result = command.Method.Invoke(null, arguments);
                failed = false;
                return result as string ?? "";
            }
            catch (TargetInvocationException exception)
            {
                Exception inner = exception.InnerException ?? exception;
                if (inner is DevCommandException)
                    return inner.Message;

                Debug.LogException(inner);
                return $"{command.Name} failed: {inner.Message}";
            }
        }

        private static bool TryConvert(string text, Type type, out object value)
        {
            value = null;
            if (type == typeof(string))
            {
                value = text;
                return true;
            }

            if (type == typeof(int))
            {
                bool parsed = int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number);
                value = number;
                return parsed;
            }

            if (type == typeof(float))
            {
                bool parsed = float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float number);
                value = number;
                return parsed;
            }

            if (type == typeof(bool))
            {
                switch (text.ToLowerInvariant())
                {
                    case "true": case "1": case "yes": case "on":
                        value = true;
                        return true;
                    case "false": case "0": case "no": case "off":
                        value = false;
                        return true;
                    default:
                        return false;
                }
            }

            if (type.IsEnum)
            {
                string wanted = Normalize(text);
                foreach (string name in Enum.GetNames(type))
                {
                    if (Normalize(name) == wanted)
                    {
                        value = Enum.Parse(type, name);
                        return true;
                    }
                }
            }

            return false;
        }

        private static string TypeLabel(Type type)
        {
            if (type == typeof(int)) return "whole number";
            if (type == typeof(float)) return "number";
            if (type == typeof(bool)) return "true/false";
            return type.IsEnum ? type.Name : "value";
        }

        /// <summary>Lowercase with spaces removed, for forgiving name matching.</summary>
        public static string Normalize(string text)
        {
            return new string((text ?? "").Where(character => !char.IsWhiteSpace(character)).ToArray())
                .ToLowerInvariant();
        }

        // ---------- Autocomplete ----------

        /// <summary>
        /// Options for the word being typed at the end of the line. <paramref name="replaceStart"/> is where
        /// that word starts, so picking an option replaces it.
        /// </summary>
        public static List<DevSuggestion> GetSuggestions(string line, out int replaceStart)
        {
            EnsureLoaded();
            line ??= "";
            replaceStart = line.Length;
            if (line.Trim().Length == 0)
                return new List<DevSuggestion>();

            List<DevToken> tokens = Tokenize(line);
            bool startsNewWord = char.IsWhiteSpace(line[line.Length - 1]) && tokens[tokens.Count - 1].Closed;

            string partial;
            int wordIndex;
            if (startsNewWord)
            {
                partial = "";
                wordIndex = tokens.Count;
            }
            else
            {
                DevToken last = tokens[tokens.Count - 1];
                partial = last.Text;
                wordIndex = tokens.Count - 1;
                replaceStart = last.Start;
            }

            IEnumerable<DevSuggestion> options;
            if (wordIndex == 0)
            {
                options = Commands.Select(command => new DevSuggestion(
                    command.Name,
                    JoinHint(command.ArgumentsLabel, command.Description)));
            }
            else if (TryGetCommand(tokens[0].Text, out DevCommand command) && wordIndex - 1 < command.Parameters.Length)
            {
                options = GetArgumentOptions(command.Parameters[wordIndex - 1]);
            }
            else
            {
                return new List<DevSuggestion>();
            }

            return Filter(options, partial);
        }

        /// <summary>The line with the word being typed replaced by the option, ready for the next word.</summary>
        public static string ApplySuggestion(string line, int replaceStart, DevSuggestion suggestion)
        {
            line ??= "";
            string value = suggestion.Value.Any(char.IsWhiteSpace) ? $"\"{suggestion.Value}\"" : suggestion.Value;
            return line.Substring(0, Mathf.Clamp(replaceStart, 0, line.Length)) + value + " ";
        }

        private static IEnumerable<DevSuggestion> GetArgumentOptions(ParameterInfo parameter)
        {
            DevSuggestAttribute suggest = parameter.GetCustomAttribute<DevSuggestAttribute>();
            if (suggest != null && _suggestionSources.TryGetValue(suggest.Source, out MethodInfo source))
            {
                try
                {
                    return (source.Invoke(null, null) as IEnumerable<DevSuggestion>)?.ToList() ??
                           new List<DevSuggestion>();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception.InnerException ?? exception);
                    return new List<DevSuggestion>();
                }
            }

            Type type = parameter.ParameterType;
            if (type.IsEnum)
                return Enum.GetNames(type).Select(name => new DevSuggestion(name));
            if (type == typeof(bool))
                return new[] { new DevSuggestion("true"), new DevSuggestion("false") };

            return Enumerable.Empty<DevSuggestion>();
        }

        // Options starting with what's typed first, then ones containing it.
        private static List<DevSuggestion> Filter(IEnumerable<DevSuggestion> options, string partial)
        {
            string typed = Normalize(partial);
            List<DevSuggestion> all = options.ToList();
            return all
                .Where(option => Normalize(option.Value).StartsWith(typed, StringComparison.Ordinal))
                .Concat(all.Where(option =>
                    !Normalize(option.Value).StartsWith(typed, StringComparison.Ordinal) &&
                    Normalize(option.Value).Contains(typed)))
                .Take(MaxSuggestions)
                .ToList();
        }

        private static string JoinHint(string first, string second)
        {
            if (string.IsNullOrEmpty(first)) return second ?? "";
            if (string.IsNullOrEmpty(second)) return first;
            return first + "  —  " + second;
        }

        // ---------- Splitting ----------

        public static List<DevToken> Tokenize(string line)
        {
            List<DevToken> tokens = new List<DevToken>();
            int i = 0;
            while (i < line.Length)
            {
                if (char.IsWhiteSpace(line[i]))
                {
                    i++;
                    continue;
                }

                int start = i;
                if (line[i] == '"')
                {
                    int close = line.IndexOf('"', i + 1);
                    if (close < 0)
                    {
                        tokens.Add(new DevToken(line.Substring(i + 1), start, closed: false));
                        break;
                    }

                    tokens.Add(new DevToken(line.Substring(i + 1, close - i - 1), start, closed: true));
                    i = close + 1;
                    continue;
                }

                while (i < line.Length && !char.IsWhiteSpace(line[i]))
                    i++;

                tokens.Add(new DevToken(line.Substring(start, i - start), start, closed: true));
            }

            return tokens;
        }
    }
}
