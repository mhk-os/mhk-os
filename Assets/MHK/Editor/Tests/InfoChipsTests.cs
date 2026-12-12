using System.Collections.Generic;
using System.Linq;
using MHK.Modding;
using MHK.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.Tests
{
    public class InfoChipsTests
    {
        readonly List<ScriptableObject> assets = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var asset in assets) Object.DestroyImmediate(asset);
            assets.Clear();
        }

        [TestCase("{0} | {1}")]
        [TestCase("{0}|{1}")]
        [TestCase("{0} + {1}")]
        [TestCase("{0} \u00b7 {1}")]
        public void SetFormat_SeparatesTemplateMetadataWithoutSplittingPlayerText(string format)
        {
            var row = new Label("Previous race | Previous cup");

            InfoChips.SetFormat(row, format, "Hank | dry + wet", "150cc");

            Assert.AreEqual("", row.text);
            CollectionAssert.AreEqual(new[] { "Hank | dry + wet", "150cc" }, Texts(row));
        }

        [Test]
        public void SetFormat_PreservesTranslatedOrderAndCompositeFormatting()
        {
            var row = new VisualElement();

            InfoChips.SetFormat(row, "{1} | Runde {0:N0} | {{Finale}}", 2, "Der lange Cup | Regen + Nacht");

            CollectionAssert.AreEqual(new[] { "Der lange Cup | Regen + Nacht", "Runde 2", "{Finale}" }, Texts(row));
        }

        [Test]
        public void Set_ReplacesPreviousMetadataAndKeepsContentNamesWhole()
        {
            var row = new Label("Old plain text");
            InfoChips.Set(row, "Old track", "Old weather");

            InfoChips.Set(row, "Island | Reef + Cove", null, "", "Rain");

            Assert.AreEqual("", row.text);
            CollectionAssert.AreEqual(new[] { "Island | Reef + Cove", "Rain" }, Texts(row));
        }

        [Test]
        public void Set_HidesAnEmptyRowAndRestoresItWhenMetadataReturns()
        {
            var row = new VisualElement();
            InfoChips.Set(row, "Previous race");
            InfoChips.Set(row);
            Assert.AreEqual(DisplayStyle.None, row.style.display.value);
            Assert.IsEmpty(Texts(row));

            InfoChips.Set(row, "After race 2 of 4", "Cup | Island + Reef");

            Assert.AreEqual(DisplayStyle.Flex, row.style.display.value);
            CollectionAssert.AreEqual(new[] { "After race 2 of 4", "Cup | Island + Reef" }, Texts(row));
        }

        [Test]
        public void SettingChoice_MetadataFollowsSelectionAndDoesNotSplitOrdinaryControlText()
        {
            var row = new VisualElement();
            var button = new Button();
            var label = new Label { name = "setting-value-label" };
            button.Add(label);
            row.Add(button);
            var selected = 0;
            var choice = new SettingChoice(row, row, () => 2, () => selected,
                _ => "Island | Reef + Cove", i => selected = i)
            {
                Metadata = i => i == 0 ? new[] { "Version 1.3", "Oct 2026" } : new[] { "Current version" },
            };
            choice.Refresh();

            choice.Step(1);

            Assert.AreEqual(1, selected);
            CollectionAssert.AreEqual(new[] { "Current version" }, Texts(label));
            choice.Metadata = _ => System.Array.Empty<string>();
            choice.Refresh();
            Assert.AreEqual(DisplayStyle.None, label.style.display.value);
            choice.Metadata = null;
            choice.Refresh();
            Assert.IsEmpty(Texts(label));
            Assert.AreEqual(DisplayStyle.Flex, label.style.display.value);
            Assert.AreEqual("Island | Reef + Cove", label.text);
        }

        [Test]
        public void AddVariant_GivesEachChangedOptionItsOwnChipWithoutSplittingItsName()
        {
            var pack = Make<ContentPack>("ui-tests");
            var track = Make<TrackDefinition>("ui-tests.track");
            pack.content.Add(track);
            var direction = Make<TrackModifierDefinition>("ui-tests.direction");
            var weather = Make<TrackModifierDefinition>("ui-tests.weather");
            weather.order = 1;
            pack.content.Add(direction);
            pack.content.Add(weather);
            Option(pack, track, direction, "forward", "Forward", true);
            Option(pack, track, direction, "reverse", "Reverse | drift + turn", false);
            Option(pack, track, weather, "dry", "Dry", true);
            Option(pack, track, weather, "rain", "Rain | dawn + dusk", false);
            var registry = new ContentRegistry();
            registry.RegisterRoot(pack);
            var variant = TrackVariants.Of(track, registry).Resolve("ui-tests.reverse+ui-tests.rain");
            var row = new VisualElement();

            InfoChips.AddVariant(row, variant);

            CollectionAssert.AreEqual(new[] { "Reverse | drift + turn", "Rain | dawn + dusk" }, Texts(row));
            var defaults = new VisualElement();
            InfoChips.AddVariant(defaults, variant.Set.Default);
            Assert.IsEmpty(Texts(defaults));
        }

        [Test]
        public void AddVariant_SeparatesCanonicalOptionsWhenTheTrackIsNotInstalled()
        {
            var row = new VisualElement();

            InfoChips.AddVariant(row, "ui-tests.missing-track", "ui-tests.reverse+ui-tests.rain");

            CollectionAssert.AreEqual(new[] { "ui-tests.reverse", "ui-tests.rain" }, Texts(row));
        }

        T Make<T>(string name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            asset.name = name;
            assets.Add(asset);
            return asset;
        }

        void Option(ContentPack pack, TrackDefinition track, TrackModifierDefinition modifier, string id, string label, bool isDefault)
        {
            var option = Make<TrackOptionDefinition>("ui-tests." + id);
            option.modifierId = modifier.Id;
            option.order = isDefault ? 0 : 1;
            var serialized = new SerializedObject(option);
            serialized.FindProperty("displayName").stringValue = label;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            pack.content.Add(option);
            var overlay = Make<TrackOverlayDefinition>(track.Id + "." + id);
            overlay.trackId = track.Id;
            overlay.optionId = option.Id;
            overlay.isDefault = isDefault;
            pack.content.Add(overlay);
        }

        static string[] Texts(VisualElement row) => row.Query<Label>(className: "info-chip-label").ToList().Select(label => label.text).ToArray();
    }
}
