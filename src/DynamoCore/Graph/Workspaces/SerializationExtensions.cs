using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Dynamo.Engine;
using Newtonsoft.Json;

namespace Dynamo.Graph.Workspaces
{
    /// <summary>
    /// Contains methods for serializing a WorkspaceModel to json.
    /// </summary>
    public static class SerializationExtensions
    {
        /// <summary>
        /// Save a Workspace to json.
        /// </summary>
        /// <returns>A string representing the serialized WorkspaceModel.</returns>
        internal static string ToJson(this WorkspaceModel workspace, EngineController engine)
        {
            var logger = engine != null ? engine.AsLogger() : null;

            var settings = new JsonSerializerSettings
            {
                Error = (sender, args) =>
                {
                    args.ErrorContext.Handled = true;
                    Console.WriteLine(args.ErrorContext.Error);
                },
                ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
                TypeNameHandling = TypeNameHandling.Auto,
                Formatting = Formatting.Indented,
                Culture = CultureInfo.InvariantCulture,
                Converters = new List<JsonConverter>{
                        new ConnectorConverter(logger),                        
                        new WorkspaceWriteConverter(engine),
                        new DummyNodeWriteConverter(),
                        new TypedParameterConverter(),
                        new NodeLibraryDependencyConverter(logger),
                        new LinterManagerConverter(logger)
                    },
                ReferenceResolverProvider = () => { return new IdReferenceResolver(); }
            };

            var json = JsonConvert.SerializeObject(workspace, settings);
            var result = ReplaceTypeDeclarations(json);

            result = SerializeIntegerSliderAs32BitType(result);

            return result;
        }

        // Match a type declaration only where it is a JSON property name of the graph format, that is an
        // unescaped quoted name followed by a colon. Any occurrence inside a string value (including json stored
        // inside a string value, where the quotes are escaped) is user data and is left alone.
        private const RegexOptions typeDeclarationRegexOptions = RegexOptions.Compiled | RegexOptions.CultureInvariant;
        // The patterns are linear in the input, without nested quantifiers. A match timeout applies to the whole
        // Replace over the whole graph json, so a fixed limit could fail to open or save a large graph,
        // for example one with megabytes of cached geometry, on a slow machine.
        private static readonly TimeSpan typeDeclarationRegexTimeout = Regex.InfiniteMatchTimeout;
        private static readonly Regex concreteTypePropertyRegex =
            new Regex(@"(?<!\\)""ConcreteType""(?=\s*:)", typeDeclarationRegexOptions, typeDeclarationRegexTimeout);
        private static readonly Regex typePropertyRegex =
            new Regex(@"(?<!\\)""\$type""(?=\s*:)", typeDeclarationRegexOptions, typeDeclarationRegexTimeout);
        // The "$typeid" of the geometry cached by the Remember node, which is json stored in a string value (so its
        // quotes are escaped), was saved by earlier versions as "ConcreteTypeid". Only that property name is matched.
        private static readonly Regex legacyTypeIdPropertyRegex =
            new Regex(@"\\""ConcreteTypeid\\""(?=\s*:)", typeDeclarationRegexOptions, typeDeclarationRegexTimeout);

        /// <summary>
        /// The first Dynamo version that saves and opens string values containing "ConcreteType" or "$type" unchanged.
        /// Graphs saved by earlier versions swapped those tokens in string values as well.
        /// </summary>
        internal static readonly Version TypeDeclarationFixVersion = new Version(4, 5, 0);

        /// <summary>
        /// Strips $type references from the generated json, replacing them with 
        /// type names matching those expected by the server.
        /// Only quoted property names followed by a colon are replaced. Occurrences in string values are preserved.
        /// </summary>
        /// <param name="json">The json to parse.</param>
        /// <param name="fromServer">A flag indicating whether this json is coming from the server, and thus
        /// needs to be converted back to its Json.net friendly format.</param>
        /// <returns></returns>
        internal static string ReplaceTypeDeclarations(string json, bool fromServer = false)
        {
            return fromServer
                ? concreteTypePropertyRegex.Replace(json, "\"$$type\"")
                : typePropertyRegex.Replace(json, "\"ConcreteType\"");
        }

        /// <summary>
        /// Converts the "ConcreteType" properties of a saved graph back to the "$type" properties Json.NET expects.
        /// Graphs saved by a version older than <see cref="TypeDeclarationFixVersion"/> were written by a text
        /// replace that also rewrote string values: every "$type" was saved as "ConcreteType", and every
        /// "ConcreteType" was opened as "$type". For those graphs the same replace is applied, so that string
        /// values corrupted by earlier versions open as before. They are saved correctly the next time the graph
        /// is saved. Graphs that do not state a version (for example graphs saved without a view) are treated as
        /// saved by the current version.
        /// In every case the property name "ConcreteTypeid" of json stored in a string value is restored to
        /// "$typeid": earlier versions saved the "$typeid" of the geometry cached by the Remember node that way.
        /// A string value that merely contains the text "ConcreteTypeid" is preserved.
        /// </summary>
        /// <param name="json">The json of the saved graph.</param>
        /// <returns>The json with type declarations restored.</returns>
        internal static string ReplaceTypeDeclarationsOnOpen(string json)
        {
            var result = IsSavedBeforeTypeDeclarationFix(json)
                ? json.Replace("ConcreteType", "$type")
                : ReplaceTypeDeclarations(json, true);

            return legacyTypeIdPropertyRegex.Replace(result, "\\\"$$typeid\\\"");
        }

        /// <summary>
        /// Reads the version of Dynamo that saved the graph, at View.Dynamo.Version, and returns true
        /// if it is older than <see cref="TypeDeclarationFixVersion"/>.
        /// </summary>
        private static bool IsSavedBeforeTypeDeclarationFix(string json)
        {
            try
            {
                using (var reader = new JsonTextReader(new StringReader(json)))
                {
                    reader.DateParseHandling = DateParseHandling.None;

                    return reader.Read() && reader.TokenType == JsonToken.StartObject
                        && MoveToPropertyValue(reader, "View") && reader.TokenType == JsonToken.StartObject
                        && MoveToPropertyValue(reader, "Dynamo") && reader.TokenType == JsonToken.StartObject
                        && MoveToPropertyValue(reader, "Version") && reader.TokenType == JsonToken.String
                        && Version.TryParse((string)reader.Value, out var saved)
                        && saved < TypeDeclarationFixVersion;
                }
            }
            catch (JsonReaderException)
            {
                // Not readable json, so there is no saved version to find. Opening the graph reports the error.
                return false;
            }
        }

        /// <summary>
        /// Moves a reader positioned on the start of an object to the value of the named property of that object.
        /// </summary>
        private static bool MoveToPropertyValue(JsonReader reader, string propertyName)
        {
            while (reader.Read() && reader.TokenType == JsonToken.PropertyName)
            {
                if ((string)reader.Value == propertyName)
                {
                    return reader.Read();
                }
                reader.Skip();
            }
            return false;
        }

        [Obsolete("Remove method after obsoleting IntegerSlider and replacing it with IntegerSlider64Bit")]
        internal static string DeserializeIntegerSliderTo64BitType(string json)
        {
            var result = json;

            var rgx2 = new Regex(@"\bCoreNodeModels.Input.IntegerSlider\b");

            return rgx2.Replace(result, "CoreNodeModels.Input.IntegerSlider64Bit");
        }

        [Obsolete("Remove method after obsoleting IntegerSlider and replacing it with IntegerSlider64Bit")]
        internal static string SerializeIntegerSliderAs32BitType(string json)
        {
            var result = json;

            var rgx2 = new Regex(@"\bCoreNodeModels.Input.IntegerSlider64Bit\b");

            return rgx2.Replace(result, "CoreNodeModels.Input.IntegerSlider");
        }        
    }
}
