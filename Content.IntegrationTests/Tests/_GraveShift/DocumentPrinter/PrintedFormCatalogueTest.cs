// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server._GraveShift.DocumentPrinter;
using Content.Goobstation.Shared._GraveShift.DocumentPrinter;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.DocumentPrinter;

/// <summary>
/// Sweeps every form and category of the document printer: the text composes, stays inside what paper
/// can show, and the catalogue is consistent.
/// </summary>
public sealed class PrintedFormCatalogueTest : GameTest
{
    private const string Printer = "GraveShiftDocumentPrinter";
    private const string Blank = DocumentPrinterSystem.BlankField;

    /// <summary>
    /// Paper can hold 10000 characters; a form leaves room for what people write into it.
    /// </summary>
    private const int MaxLength = 6000;

    private static readonly HashSet<string> AllowedTags = new()
    {
        "head", "bold", "italic", "bolditalic", "color", "mono", "bullet", "form", "signature", "check",
    };

    private static readonly PrintedFormContext SampleContext =
        new("Test Station", "01.01.3000", "12:00", "1", "Green", Blank, Blank);

    [SidedDependency(Side.Server)] private DocumentPrinterSystem _sPrinter = null!;

    [Test]
    public async Task AllFormsCompose()
    {
        var map = await CreateTestMap();
        var printer = await SpawnAtPosition(Printer, map.GridCoords);

        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<DocumentPrinterComponent>(printer);

            Assert.Multiple(() =>
            {
                foreach (var form in SProtoMan.EnumeratePrototypes<PrintedFormPrototype>())
                {
                    var text = _sPrinter.BuildFormText((printer, comp), form, SampleContext);

                    Assert.That(text, Is.Not.Empty, $"Form {form.ID} is empty.");
                    Assert.That(text.Length, Is.LessThanOrEqualTo(MaxLength), $"Form {form.ID} is too long.");
                    Assert.That(text.IndexOfAny(new[] { '{', '}', '$' }), Is.EqualTo(-1),
                        $"Form {form.ID} has a placeholder left in its text.");
                    Assert.That(text.Contains("[form]") || text.Contains("[signature]"),
                        $"Form {form.ID} has nothing to fill in or sign.");

                    if (!FormattedMessage.TryParse(text, out var nodes, out var error))
                    {
                        Assert.Fail($"Form {form.ID} is not valid markup: {error}");
                        continue;
                    }

                    foreach (var node in nodes)
                    {
                        if (node.Name == null)
                            continue;

                        Assert.That(AllowedTags, Does.Contain(node.Name),
                            $"Form {form.ID} uses the tag [{node.Name}], which paper does not show.");
                    }
                }
            });
        });
    }

    [Test]
    public async Task FormNumbersAreUnique()
    {
        await Server.WaitAssertion(() =>
        {
            var seen = new Dictionary<(string Category, int Number), string>();

            Assert.Multiple(() =>
            {
                foreach (var form in SProtoMan.EnumeratePrototypes<PrintedFormPrototype>())
                {
                    Assert.That(form.Number, Is.InRange(1, 99), $"Form {form.ID} has a number outside 1 to 99.");
                    Assert.That(SProtoMan.HasIndex(form.Category), $"Form {form.ID} names an unknown category.");

                    var key = (form.Category.Id, form.Number);
                    if (seen.TryGetValue(key, out var other))
                        Assert.Fail($"Forms {form.ID} and {other} share the number {form.Number} in {form.Category.Id}.");
                    else
                        seen.Add(key, form.ID);
                }
            });
        });
    }

    [Test]
    public async Task EveryCategoryIsUsable()
    {
        await Server.WaitAssertion(() =>
        {
            var used = SProtoMan.EnumeratePrototypes<PrintedFormPrototype>()
                .Select(form => form.Category.Id)
                .ToHashSet();
            var factory = SEntMan.ComponentFactory;

            Assert.Multiple(() =>
            {
                foreach (var category in SProtoMan.EnumeratePrototypes<PrintedFormCategoryPrototype>())
                {
                    Assert.That(used, Does.Contain(category.ID), $"Category {category.ID} has no forms.");

                    if (!SProtoMan.TryIndex(category.Paper, out var paper))
                    {
                        Assert.Fail($"Category {category.ID} prints on an unknown entity, {category.Paper.Id}.");
                        continue;
                    }

                    Assert.That(paper.TryComp<PaperComponent>(out _, factory),
                        $"Category {category.ID} prints on {category.Paper.Id}, which is not paper.");
                }
            });
        });
    }

    [Test]
    public async Task ContextWithoutStationIsBlank()
    {
        var map = await CreateTestMap();
        var printer = await SpawnAtPosition(Printer, map.GridCoords);

        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<DocumentPrinterComponent>(printer);
            var context = _sPrinter.GetFormContext((printer, comp), null, null);

            Assert.Multiple(() =>
            {
                Assert.That(context.Station, Is.EqualTo(Blank));
                Assert.That(context.Alert, Is.EqualTo(Blank));
                Assert.That(context.Name, Is.EqualTo(Blank));
                Assert.That(context.Job, Is.EqualTo(Blank));
                Assert.That(context.Date, Is.Not.Empty);
                Assert.That(context.Time, Is.Not.Empty);
                Assert.That(context.Shift, Is.Not.Empty);
            });
        });
    }

    [Test]
    public void SanitizeRemovesMarkup()
    {
        Assert.Multiple(() =>
        {
            Assert.That(DocumentPrinterSystem.Sanitize("a[form]b\\"), Is.EqualTo("a(form)b"));
            Assert.That(DocumentPrinterSystem.Sanitize(null), Is.EqualTo(Blank));
            Assert.That(DocumentPrinterSystem.Sanitize("  "), Is.EqualTo(Blank));
        });
    }
}
