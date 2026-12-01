using System.IO;
using System.Linq;
using CoreNodeModels;
using CoreNodeModels.Input;
using Dynamo.Graph.Workspaces;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Dynamo.Tests
{
    /// <summary>
    /// Tests for the type declaration swap between the Json.NET "$type" property
    /// and the "ConcreteType" property used in the saved graph format.
    /// </summary>
    [TestFixture]
    class SerializationExtensionsTests
    {
        private const string StringInputType = "CoreNodeModels.Input.StringInput, CoreNodeModels";

        private static string NodeJson(string typeProperty, string inputValue, string description)
        {
            var node = new JObject
            {
                { typeProperty, StringInputType },
                { "NodeType", "StringInputNode" },
                { "InputValue", inputValue },
                { "Description", description }
            };

            return new JObject { { "Nodes", new JArray(node) } }.ToString();
        }

        [Test]
        [Category("UnitTests")]
        public void WhenOpeningGraphThenConcreteTypePropertyBecomesTypeDeclaration()
        {
            var json = NodeJson("ConcreteType", "a string", "Creates a string");

            var result = SerializationExtensions.ReplaceTypeDeclarations(json, true);

            var node = (JObject)JObject.Parse(result)["Nodes"][0];
            Assert.AreEqual(StringInputType, node.Value<string>("$type"));
            Assert.IsNull(node.Property("ConcreteType"));
        }

        [Test]
        [Category("UnitTests")]
        public void WhenSavingGraphThenTypeDeclarationBecomesConcreteTypeProperty()
        {
            var json = NodeJson("$type", "a string", "Creates a string");

            var result = SerializationExtensions.ReplaceTypeDeclarations(json);

            var node = (JObject)JObject.Parse(result)["Nodes"][0];
            Assert.AreEqual(StringInputType, node.Value<string>("ConcreteType"));
            Assert.IsNull(node.Property("$type"));
        }

        [Test]
        [Category("UnitTests")]
        [TestCase("{\"ConcreteType\":\"A, B\",\"InputValue\":\"ConcreteType\"}", "{\"$type\":\"A, B\",\"InputValue\":\"ConcreteType\"}")]
        [TestCase("{\"ConcreteType\" : \"A, B\", \"InputValue\" : \"ConcreteType\"}", "{\"$type\" : \"A, B\", \"InputValue\" : \"ConcreteType\"}")]
        [TestCase("{\"ConcreteType\"\r\n:\"A, B\",\"Values\":[\"ConcreteType\",\"x\"]}", "{\"$type\"\r\n:\"A, B\",\"Values\":[\"ConcreteType\",\"x\"]}")]
        public void WhenJsonFormattingVariesThenOnlyPropertyNamesAreSwapped(string saved, string opened)
        {
            Assert.AreEqual(opened, SerializationExtensions.ReplaceTypeDeclarations(saved, true));
            Assert.AreEqual(saved, SerializationExtensions.ReplaceTypeDeclarations(opened));
        }

        [Test]
        [Category("UnitTests")]
        public void WhenOpeningGraphThenConcreteTypeInStringValuesIsPreserved()
        {
            var inputValue = "ConcreteType";
            var description = "Saved with value of \"ConcreteType\", not ConcreteType: or $type";
            var json = NodeJson("ConcreteType", inputValue, description);

            var result = SerializationExtensions.ReplaceTypeDeclarations(json, true);

            var node = (JObject)JObject.Parse(result)["Nodes"][0];
            Assert.AreEqual(StringInputType, node.Value<string>("$type"));
            Assert.AreEqual(inputValue, node.Value<string>("InputValue"));
            Assert.AreEqual(description, node.Value<string>("Description"));
        }

        [Test]
        [Category("UnitTests")]
        public void WhenSavingGraphThenTypeDeclarationInStringValuesIsPreserved()
        {
            var inputValue = "$type";
            var description = "Saved with value of \"$type\", not $type: or ConcreteType";
            var json = NodeJson("$type", inputValue, description);

            var result = SerializationExtensions.ReplaceTypeDeclarations(json);

            var node = (JObject)JObject.Parse(result)["Nodes"][0];
            Assert.AreEqual(StringInputType, node.Value<string>("ConcreteType"));
            Assert.AreEqual(inputValue, node.Value<string>("InputValue"));
            Assert.AreEqual(description, node.Value<string>("Description"));
        }

        [Test]
        [Category("UnitTests")]
        public void WhenSavingThenOpeningGraphThenStringValuesRoundTrip()
        {
            var inputValue = "ConcreteType and $type";
            var description = "\"ConcreteType\" and \"$type\" and {\"$typeid\":\"a\"}";
            var json = NodeJson("$type", inputValue, description);

            var saved = SerializationExtensions.ReplaceTypeDeclarations(json);
            var opened = SerializationExtensions.ReplaceTypeDeclarations(saved, true);

            Assert.AreEqual(json, opened);
            var node = (JObject)JObject.Parse(opened)["Nodes"][0];
            Assert.AreEqual(StringInputType, node.Value<string>("$type"));
            Assert.AreEqual(inputValue, node.Value<string>("InputValue"));
            Assert.AreEqual(description, node.Value<string>("Description"));
        }

        [Test]
        [Category("UnitTests")]
        public void WhenJsonIsStoredInStringValueThenItsPropertyNamesAreNotSwapped()
        {
            var embedded = "{\"$type\": 1, \"ConcreteType\": 2, \"$typeid\": \"a\"}";
            var json = NodeJson("$type", embedded, "Embedded json");

            var saved = SerializationExtensions.ReplaceTypeDeclarations(json);
            var opened = SerializationExtensions.ReplaceTypeDeclarations(saved, true);

            var savedNode = (JObject)JObject.Parse(saved)["Nodes"][0];
            Assert.AreEqual(embedded, savedNode.Value<string>("InputValue"));
            Assert.AreEqual(json, opened);
        }

        private static string GraphJson(string dynamoVersion, string typeProperty, string inputValue)
        {
            var graph = JObject.Parse(NodeJson(typeProperty, inputValue, "Test"));
            if (dynamoVersion != null)
            {
                graph["View"] = new JObject { { "Dynamo", new JObject { { "Version", dynamoVersion } } } };
            }
            return graph.ToString();
        }

        [Test]
        [Category("UnitTests")]
        public void WhenGraphIsSavedByCurrentVersionThenOpeningPreservesStringValues()
        {
            var cache = "[{\"$typeid\":\"a\"}] ConcreteType {\"ConcreteType\": 1}";
            var json = GraphJson(SerializationExtensions.TypeDeclarationFixVersion.ToString(), "ConcreteType", cache);

            var opened = SerializationExtensions.ReplaceTypeDeclarationsOnOpen(json);

            var node = (JObject)JObject.Parse(opened)["Nodes"][0];
            Assert.AreEqual(StringInputType, node.Value<string>("$type"));
            Assert.AreEqual(cache, node.Value<string>("InputValue"));
        }

        [Test]
        [Category("UnitTests")]
        [TestCase("4.2.0.4815")]
        [TestCase("3.0")]
        [TestCase("4.5.0.1")]
        [TestCase(null)]
        public void WhenGraphHasRememberCacheFromEarlierVersionThenOpeningRestoresItsTypeId(string dynamoVersion)
        {
            // Earlier versions saved the "$typeid" of the cached geometry json of the Remember node as "ConcreteTypeid".
            var savedCache = "[{\"ConcreteTypeid\":\"dynamo.geometry:sab-1.0.0\"}]";
            var expectedCache = "[{\"$typeid\":\"dynamo.geometry:sab-1.0.0\"}]";
            var json = GraphJson(dynamoVersion, "ConcreteType", savedCache);

            var opened = SerializationExtensions.ReplaceTypeDeclarationsOnOpen(json);

            var node = (JObject)JObject.Parse(opened)["Nodes"][0];
            Assert.AreEqual(StringInputType, node.Value<string>("$type"));
            Assert.AreEqual(expectedCache, node.Value<string>("InputValue"));
        }

        [Test]
        [Category("UnitTests")]
        public void WhenGraphIsSavedByOlderVersionThenValueSavedAsConcreteTypeOpensAsTypeDeclaration()
        {
            // Earlier versions saved the string "$type" as "ConcreteType" and swapped it back when opening.
            var json = GraphJson("4.2.0.4815", "ConcreteType", "ConcreteType");

            var opened = SerializationExtensions.ReplaceTypeDeclarationsOnOpen(json);

            var node = (JObject)JObject.Parse(opened)["Nodes"][0];
            Assert.AreEqual("$type", node.Value<string>("InputValue"));
        }

        [Test]
        [Category("UnitTests")]
        public void WhenViewDoesNotHoldTheVersionThenVersionInStringValueIsIgnored()
        {
            // A version inside a string value is not the version that saved the graph, so it is not read.
            var inputValue = "\"Dynamo\": { \"Version\": \"3.0\" }, ConcreteType";
            var json = GraphJson(null, "ConcreteType", inputValue);

            var opened = SerializationExtensions.ReplaceTypeDeclarationsOnOpen(json);

            var node = (JObject)JObject.Parse(opened)["Nodes"][0];
            Assert.AreEqual(StringInputType, node.Value<string>("$type"));
            Assert.AreEqual(inputValue, node.Value<string>("InputValue"));
        }

        [Test]
        [Category("UnitTests")]
        [TestCase("4.5.0.1")]
        [TestCase(null)]
        public void WhenStringContainsConcreteTypeidTextThenOpeningPreservesIt(string dynamoVersion)
        {
            // Only the property name of json stored in a string value is restored, not the text itself.
            // (A string holding a quoted "ConcreteTypeid" followed by a colon cannot be told apart from the
            // cached json of the Remember node saved by earlier versions, and is restored.)
            var inputValue = "ConcreteTypeid and \"ConcreteTypeid\" and ConcreteTypeid: 1";
            var json = GraphJson(dynamoVersion, "ConcreteType", inputValue);

            var opened = SerializationExtensions.ReplaceTypeDeclarationsOnOpen(json);

            var node = (JObject)JObject.Parse(opened)["Nodes"][0];
            Assert.AreEqual(inputValue, node.Value<string>("InputValue"));
        }

        [Test]
        [Category("UnitTests")]
        public void WhenNodeHoldsADynamoVersionThenOnlyTheViewVersionDecidesHowToOpen()
        {
            // A "Dynamo" object with an old version outside of the View block must not make a current graph legacy.
            var json = GraphJson("4.5.0.1", "ConcreteType", "ConcreteType");
            var graph = JObject.Parse(json);
            graph["Nodes"][0]["Dynamo"] = new JObject { { "Version", "3.0" } };

            var opened = SerializationExtensions.ReplaceTypeDeclarationsOnOpen(graph.ToString());

            var node = (JObject)JObject.Parse(opened)["Nodes"][0];
            Assert.AreEqual("ConcreteType", node.Value<string>("InputValue"));
        }

        [Test]
        [Category("UnitTests")]
        public void WhenGraphIsNotJsonThenOpeningDoesNotThrow()
        {
            Assert.DoesNotThrow(() => SerializationExtensions.ReplaceTypeDeclarationsOnOpen("{ \"View\": "));
        }

        [Test]
        [Category("UnitTests")]
        [TestCase(null)]
        [TestCase("not a version")]
        public void WhenGraphDoesNotStateAVersionThenOpeningPreservesStringValues(string dynamoVersion)
        {
            // Graphs saved without a view, for example headless, have no version.
            var json = GraphJson(dynamoVersion, "ConcreteType", "ConcreteType");

            var opened = SerializationExtensions.ReplaceTypeDeclarationsOnOpen(json);

            var node = (JObject)JObject.Parse(opened)["Nodes"][0];
            Assert.AreEqual("ConcreteType", node.Value<string>("InputValue"));
        }
    }

    /// <summary>
    /// Tests the type declaration swap on whole graphs, through saving and opening.
    /// </summary>
    [TestFixture]
    class SerializationExtensionsGraphTests : DynamoModelTestBase
    {
        [Test]
        [Category("UnitTests")]
        [TestCase("ConcreteType")]
        [TestCase("$type")]
        [TestCase("ConcreteTypeid")]
        [TestCase("$typeid")]
        [TestCase("ConcreteType $type \"ConcreteType\": \"$type\":")]
        public void WhenStringNodeIsSavedAndReopenedThenItsValueIsPreserved(string value)
        {
            CurrentDynamoModel.AddNodeToCurrentWorkspace(new StringInput { Value = value }, true);
            var json = CurrentDynamoModel.CurrentWorkspace.ToJson(CurrentDynamoModel.EngineController);
            var path = GetNewFileNameOnTempPath(".dyn");
            File.WriteAllText(path, json);

            OpenModel(path);

            var node = CurrentDynamoModel.CurrentWorkspace.Nodes.OfType<StringInput>().Single();
            Assert.AreEqual(value, node.Value);
        }

        [Test]
        [Category("UnitTests")]
        public void WhenGraphSavedByOlderVersionHasRememberCacheThenCacheIsRestoredAndSavedUnchanged()
        {
            var path = Path.Combine(TestDirectory, @"core\GeometryTestFiles\tesselationwithcoincidentgridsRemember.dyn");

            OpenModel(path);

            var remember = CurrentDynamoModel.CurrentWorkspace.Nodes.OfType<Remember>().Single();
            StringAssert.Contains("\"$typeid\":\"dynamo.geometry:sab-1.0.0\"", remember.Cache);
            StringAssert.DoesNotContain("ConcreteTypeid", remember.Cache);

            // Saved by the current version, and opened again, the cache is the same.
            var cache = remember.Cache;
            var json = CurrentDynamoModel.CurrentWorkspace.ToJson(CurrentDynamoModel.EngineController);
            StringAssert.DoesNotContain("ConcreteTypeid", json);
            var resavedPath = GetNewFileNameOnTempPath(".dyn");
            File.WriteAllText(resavedPath, json);

            OpenModel(resavedPath);

            remember = CurrentDynamoModel.CurrentWorkspace.Nodes.OfType<Remember>().Single();
            Assert.AreEqual(cache, remember.Cache);
        }
    }
}
