// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Server._GraveShift.Discord;
using NetCord;
using NetCord.JsonModels;
using NetCord.Rest;
using DiscordInteraction = NetCord.Interaction; // "Interaction" alone is a namespace of these tests

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The translation between the records of the Discord bot and those of the Discord library. It needs neither a server nor Discord.
/// </summary>
[TestFixture]
[TestOf(typeof(NetCordMapping))]
public sealed class ClerkMappingTest
{
    private const ulong Guild = 1;
    private const ulong Bot = 2;
    private const string Pings = "@everyone @here <@&1> <@1> <@!1>";

    private static readonly RestClient Rest = new();

    private static string Long(int length) => new('a', length);

    private static JsonElement Json(HttpContent content)
    {
        using (content)
        {
            var part = content is MultipartFormDataContent parts ? parts.Single() : content;
            return JsonDocument.Parse(part.ReadAsStringAsync().GetAwaiter().GetResult()).RootElement;
        }
    }

    private static MessageOptions Edited(ClerkPost post) => InteractionCallback.ModifyMessage(NetCordMapping.ToEdit(post)).Data;

    /// <summary>
    /// All ways in which a post can go to Discord.
    /// </summary>
    private static Dictionary<string, AllowedMentionsProperties?> Mentions(ClerkPost post) => new()
    {
        ["message"] = NetCordMapping.ToMessage(post).AllowedMentions,
        ["edit"] = Edited(post).AllowedMentions,
        ["forum"] = NetCordMapping.ToForumMessage(post).AllowedMentions,
        ["follow-up"] = NetCordMapping.ToFollowUp(post, false).AllowedMentions,
    };

    #region Pings

    [Test]
    [Description("Whatever a text says, it pings nobody.")]
    public void TextPingsNobody()
    {
        var post = new ClerkPost(Pings) { Embeds = [new ClerkEmbed { Title = Pings, Text = Pings }] };
        using (Assert.EnterMultipleScope())
        {
            foreach (var (way, mentions) in Mentions(post))
            {
                Assert.That(mentions, Is.Not.Null, way);
                Assert.That(mentions!.Everyone, Is.False, way);
                Assert.That(mentions.ReplyMention, Is.False, way);
                // Null would mean "all of them".
                Assert.That(mentions.AllowedRoles, Is.Not.Null.And.Empty, way);
                Assert.That(mentions.AllowedUsers, Is.Not.Null.And.Empty, way);
            }

            // What really goes over the wire.
            foreach (var json in new[] { Json(NetCordMapping.ToMessage(post).Serialize()), Json(Edited(post).Serialize()) })
            {
                Assert.That(json.GetProperty("allowed_mentions").GetRawText(), Is.EqualTo("""{"roles":[],"users":[],"parse":[]}"""));
            }
        }
    }

    [Test]
    [Description("The one role that a post names is pinged, and nothing else.")]
    public void OnlyNamedRoleIsPinged()
    {
        var post = new ClerkPost(Pings) { PingRole = 77 };
        using (Assert.EnterMultipleScope())
        {
            Assert.That(NetCordMapping.ToMessage(post).Content, Is.EqualTo($"<@&77> {Pings}"));
            foreach (var (way, mentions) in Mentions(post))
            {
                Assert.That(mentions!.Everyone, Is.False, way);
                Assert.That(mentions.AllowedRoles, Is.EqualTo(new ulong[] { 77 }), way);
                Assert.That(mentions.AllowedUsers, Is.Not.Null.And.Empty, way);
            }
        }
    }

    #endregion

    #region Posts

    [Test]
    [Description("Buttons stand in rows of five below the menus, with the right colours.")]
    public void ButtonsAndMenu()
    {
        ClerkButtonStyle[] styles = [ClerkButtonStyle.Grey, ClerkButtonStyle.Blue, ClerkButtonStyle.Green, ClerkButtonStyle.Red];
        var post = new ClerkPost("Text")
        {
            Menus =
            [
                new ClerkMenu("nc:menu", "Pick", [new("One", "1", "First", true), new("Two", "2")]) { Min = 0, Max = 2 },
                new ClerkMenu("nc:other", "Pick more", [new("One", "1")]),
            ],
            Buttons =
            [
                ..styles.Select((s, i) => new ClerkButton($"nc:{i}", $"Button {i}", s)),
                new ClerkButton("", "Address") { Url = "https://example.com" },
                new ClerkButton("nc:last", "Last") { Disabled = true },
            ],
        };

        var rows = NetCordMapping.ToMessage(post).Components!.ToList();
        Assert.That(rows, Has.Count.EqualTo(4));
        var menu = (StringMenuProperties) rows[0];
        var other = (StringMenuProperties) rows[1];
        var first = ((ActionRowProperties) rows[2]).Buttons.ToList();
        var second = ((ActionRowProperties) rows[3]).Buttons.ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That((menu.CustomId, menu.Placeholder, menu.MinValues, menu.MaxValues), Is.EqualTo(("nc:menu", "Pick", 0, 2)));
            Assert.That(menu.Options.Select(o => (o.Label, o.Value, o.Description, o.Default)),
                Is.EqualTo(new[] { ("One", "1", "First", true), ("Two", "2", null, false) }));
            Assert.That((other.CustomId, other.Placeholder, other.Options.Count()), Is.EqualTo(("nc:other", "Pick more", 1)));
            Assert.That(first.Take(4).Select(b => b.Style),
                Is.EqualTo(new[] { ButtonStyle.Secondary, ButtonStyle.Primary, ButtonStyle.Success, ButtonStyle.Danger }));
            Assert.That(first.Take(4).Cast<ButtonProperties>().Select(b => b.CustomId), Is.EqualTo(new[] { "nc:0", "nc:1", "nc:2", "nc:3" }));
            Assert.That(((LinkButtonProperties) first[4]).Url, Is.EqualTo("https://example.com"));
            Assert.That(first.All(b => !b.Disabled));
            Assert.That(second.Single().Disabled);
        }
    }

    [Test]
    [Description("A card keeps all its parts.")]
    public void Embed()
    {
        var time = new DateTimeOffset(2026, 7, 10, 21, 0, 0, TimeSpan.Zero);
        var post = new ClerkPost
        {
            Embeds =
            [
                new ClerkEmbed
                {
                    Title = "Title",
                    Text = "Text",
                    Color = 0xB03020,
                    Fields = [new ClerkField("Name", "Value", true)],
                    Footer = "Footer",
                    Time = time,
                },
            ],
        };

        var embed = NetCordMapping.ToMessage(post).Embeds!.Single();
        var field = embed.Fields!.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That((embed.Title, embed.Description, embed.Footer?.Text, embed.Timestamp), Is.EqualTo(("Title", "Text", "Footer", time)));
            Assert.That(embed.Color.RawValue, Is.EqualTo(0xB03020));
            Assert.That((field.Name, field.Value, field.Inline), Is.EqualTo(("Name", "Value", true)));
        }
    }

    [Test]
    [Description("An edit replaces everything: what the new post does not have is sent as empty, or Discord would keep it.")]
    public void EditTakesAwayWhatIsGone()
    {
        var text = Json(Edited(new ClerkPost("Only text")).Serialize());
        var card = Json(Edited(new ClerkPost { Embeds = [new ClerkEmbed { Text = "Only a card" }] }).Serialize());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text.GetProperty("content").GetString(), Is.EqualTo("Only text"));
            Assert.That(text.GetProperty("embeds").GetArrayLength(), Is.Zero);
            Assert.That(text.GetProperty("components").GetArrayLength(), Is.Zero);
            Assert.That(card.GetProperty("content").GetString(), Is.Empty);
        }
    }

    [Test]
    [Description("A repeated post with the same nonce must appear only once, and a private answer must be private.")]
    public void NonceAndPrivacy()
    {
        var json = Json(NetCordMapping.ToMessage(new ClerkPost("Text"), "abc").Serialize());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(json.GetProperty("nonce").GetString(), Is.EqualTo("abc"));
            Assert.That(json.GetProperty("enforce_nonce").GetBoolean());
            Assert.That(NetCordMapping.ToFollowUp(new ClerkPost("Text"), true).Flags, Is.EqualTo(MessageFlags.Ephemeral));
            Assert.That(NetCordMapping.ToFollowUp(new ClerkPost("Text"), false).Flags, Is.Null);
        }
    }

    [Test]
    [Description("A button can begin a new row before the last one is full.")]
    public void RowsOfButtons()
    {
        var buttons = Buttons(9);
        buttons[0] = buttons[0] with { StartsRow = true };
        buttons[2] = buttons[2] with { StartsRow = true };
        var rows = NetCordMapping.ToMessage(new ClerkPost("a") { Buttons = buttons }).Components!;
        Assert.That(rows.Select(r => ((ActionRowProperties) r).Buttons.Count()), Is.EqualTo(new[] { 2, 5, 2 }));
    }

    private static ClerkButton[] Buttons(int count) => Enumerable.Range(0, count).Select(i => new ClerkButton($"nc:{i}", "Button")).ToArray();

    private static ClerkButton[] Rows(int count) => Buttons(count).Select(b => b with { StartsRow = true }).ToArray();

    private static ClerkMenu Menu(int count, string id = "nc:menu") => new(id, "Pick", Enumerable.Range(0, count).Select(i => new ClerkMenuOption("Option", $"{i}")).ToArray());

    private static ClerkMenu[] Menus(int count) => Enumerable.Range(0, count).Select(i => Menu(1, $"nc:menu:{i}")).ToArray();

    private static ClerkEmbed Fields(int count) => new() { Fields = Enumerable.Repeat(new ClerkField("Name", "Value"), count).ToArray() };

    private static IEnumerable<TestCaseData> PostLimits()
    {
        yield return Case("text", new ClerkPost(Long(2000)), new ClerkPost(Long(2001)));
        yield return Case("text with ping", new ClerkPost(Long(1993)) { PingRole = 7 }, new ClerkPost(Long(1995)) { PingRole = 7 });
        yield return Case("nothing", new ClerkPost("a"), new ClerkPost(" "));
        yield return Case("buttons", new ClerkPost("a") { Buttons = Buttons(25) }, new ClerkPost("a") { Buttons = Buttons(26) });
        yield return Case("buttons and menu", new ClerkPost("a") { Buttons = Buttons(20), Menus = [Menu(1)] }, new ClerkPost("a") { Buttons = Buttons(21), Menus = [Menu(1)] });
        yield return Case("rows", new ClerkPost("a") { Buttons = Rows(4), Menus = [Menu(1)] }, new ClerkPost("a") { Buttons = Rows(5), Menus = [Menu(1)] });
        yield return Case("menus", new ClerkPost("a") { Menus = Menus(5) }, new ClerkPost("a") { Menus = Menus(6) });
        yield return Case("buttons and menus", new ClerkPost("a") { Buttons = Buttons(5), Menus = Menus(4) }, new ClerkPost("a") { Buttons = Buttons(6), Menus = Menus(4) });
        yield return Case("same id of menus", new ClerkPost("a") { Menus = Menus(2) }, new ClerkPost("a") { Menus = [Menu(1), Menu(2)] });
        yield return Case("rows without menu", new ClerkPost("a") { Buttons = Rows(5) }, new ClerkPost("a") { Buttons = Rows(6) });
        yield return Case("menu", new ClerkPost("a") { Menus = [Menu(25)] }, new ClerkPost("a") { Menus = [Menu(26)] });
        yield return Case("choices in menu", new ClerkPost("a") { Menus = [Menu(2) with { Max = 2 }] }, new ClerkPost("a") { Menus = [Menu(2) with { Max = 3 }] });
        yield return Case("label", new ClerkPost("a") { Buttons = [new("nc:a", Long(80))] }, new ClerkPost("a") { Buttons = [new("nc:a", Long(81))] });
        yield return Case("id", new ClerkPost("a") { Buttons = [new(Long(100), "a")] }, new ClerkPost("a") { Buttons = [new(Long(101), "a")] });
        yield return Case("same id", new ClerkPost("a") { Buttons = [new("nc:a", "a"), new("nc:b", "a")] }, new ClerkPost("a") { Buttons = [new("nc:a", "a"), new("nc:a", "b")] });
        yield return Case("fields", new ClerkPost { Embeds = [Fields(25)] }, new ClerkPost { Embeds = [Fields(26)] });
        yield return Case("embed text", new ClerkPost { Embeds = [new ClerkEmbed { Text = Long(4096) }] }, new ClerkPost { Embeds = [new ClerkEmbed { Text = Long(4097) }] });
        yield return Case("all embeds",
            new ClerkPost { Embeds = [new ClerkEmbed { Text = Long(4000) }, new ClerkEmbed { Text = Long(2000) }] },
            new ClerkPost { Embeds = [new ClerkEmbed { Text = Long(4000) }, new ClerkEmbed { Text = Long(2001) }] });

        static TestCaseData Case(string name, ClerkPost good, ClerkPost bad) => new TestCaseData(good, bad).SetArgDisplayNames(name);
    }

    [TestCaseSource(nameof(PostLimits))]
    [Description("A post at Discord's limit goes through, one above it is refused in every way.")]
    public void LimitsOfPosts(ClerkPost good, ClerkPost bad)
    {
        Assert.DoesNotThrow(() => Mentions(good));
        AssertRefused(() => NetCordMapping.ToMessage(bad));
        AssertRefused(() => NetCordMapping.ToEdit(bad));
        AssertRefused(() => NetCordMapping.ToForumMessage(bad));
        AssertRefused(() => NetCordMapping.ToFollowUp(bad, true));
    }

    private static void AssertRefused(Action work)
    {
        var error = Assert.Throws<ClerkException>(() => work());
        Assert.That(error!.Kind, Is.EqualTo(ClerkErrorKind.Rejected));
    }

    [Test]
    [Description("The message of a refusal does not repeat the text, which can be private.")]
    public void RefusalDoesNotRepeatText()
    {
        var error = Assert.Throws<ClerkException>(() => NetCordMapping.ToMessage(new ClerkPost(Long(2001))));
        Assert.That(error!.Message, Does.Not.Contain("aaaa").And.Contain("2001").And.Contain("2000"));
    }

    #endregion

    #region Forms

    [Test]
    [Description("A form keeps its fields and what is asked of them.")]
    public void Form()
    {
        var form = NetCordMapping.ToForm(new ClerkForm("nc:form", "Title",
        [
            new ClerkFormField("code", "Code") { MinLength = 6, MaxLength = 36, Placeholder = "ABC", Text = "123456" },
            new ClerkFormField("why", "Why?") { Long = true, Required = false },
        ]));

        var fields = form.Components.Cast<TextInputProperties>().ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That((form.CustomId, form.Title), Is.EqualTo(("nc:form", "Title")));
            Assert.That(fields.Select(f => (f.CustomId, f.Label, f.Style, f.Required)), Is.EqualTo(new[]
            {
                ("code", "Code", TextInputStyle.Short, (bool?) true),
                ("why", "Why?", TextInputStyle.Paragraph, (bool?) false),
            }));
            Assert.That((fields[0].MinLength, fields[0].MaxLength, fields[0].Placeholder, fields[0].Value), Is.EqualTo((6, 36, "ABC", "123456")));
        }
    }

    [Test]
    [Description("A form above one of Discord's limits is refused.")]
    public void LimitsOfForms()
    {
        var field = new ClerkFormField("a", "Label");
        var form = new ClerkForm("nc:form", Long(45), [field with { Label = Long(45), MaxLength = 4000, Placeholder = Long(100) }]);
        Assert.DoesNotThrow(() => NetCordMapping.ToForm(form));

        ClerkForm[] bad =
        [
            form with { Title = Long(46) },
            form with { Title = "" },
            form with { Fields = [] },
            form with { Fields = Enumerable.Range(0, 6).Select(i => field with { Id = $"{i}" }).ToArray() },
            form with { Fields = [field, field] },
            form with { Fields = [field with { Label = Long(46) }] },
            form with { Fields = [field with { MaxLength = 4001 }] },
            form with { Fields = [field with { MinLength = 5, MaxLength = 4 }] },
            form with { Fields = [field with { Placeholder = Long(101) }] },
            form with { Fields = [field with { MaxLength = 3, Text = "four" }] },
        ];
        foreach (var one in bad)
        {
            AssertRefused(() => NetCordMapping.ToForm(one));
        }
    }

    #endregion

    #region Commands

    [Test]
    [Description("Commands with the same first word become one with subcommands, and each access becomes the right Discord permission.")]
    public void Commands()
    {
        var commands = NetCordMapping.ToCommands(
        [
            new ClerkCommand("links show", "Shows.") { Access = ClerkCommandAccess.Staff },
            new ClerkCommand("link", "Links.") { Options = [new ClerkOption("code", "The code.") { Required = true, Min = 6, Max = 36 }] },
            new ClerkCommand("links add", "Adds.")
            {
                Access = ClerkCommandAccess.Staff,
                Options =
                [
                    new ClerkOption("person", "Who.", ClerkOptionKind.User) { Required = true },
                    new ClerkOption("account", "Account.") { Suggests = true },
                    new ClerkOption("days", "Days.", ClerkOptionKind.Number) { Min = 0, Max = 10 },
                    new ClerkOption("main", "Main.", ClerkOptionKind.YesNo),
                    new ClerkOption("how", "How.") { Choices = [new ClerkChoice("Name", "value")] },
                ],
            },
            new ClerkCommand("clerk", "Set-up.") { Access = ClerkCommandAccess.Administrators },
        ]);

        Assert.That(commands.Select(c => c.Name), Is.EqualTo(new[] { "clerk", "link", "links" }));
        var code = commands[1].Options!.Single();
        var subs = commands[2].Options!.ToList();
        var options = subs[0].Options!.ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(commands.Select(c => c.DefaultGuildUserPermissions),
                Is.EqualTo(new Permissions?[] { default(Permissions), null, Permissions.ModerateUsers }));
            Assert.That((code.Name, code.Type, code.Required, code.MinLength, code.MaxLength, code.Autocomplete),
                Is.EqualTo(("code", ApplicationCommandOptionType.String, true, 6, 36, (bool?) null)));

            Assert.That(subs.Select(s => (s.Name, s.Type, s.Description)), Is.EqualTo(new[]
            {
                ("add", ApplicationCommandOptionType.SubCommand, "Adds."),
                ("show", ApplicationCommandOptionType.SubCommand, "Shows."),
            }));
            Assert.That(options.Select(o => o.Type), Is.EqualTo(new[]
            {
                ApplicationCommandOptionType.User,
                ApplicationCommandOptionType.String,
                ApplicationCommandOptionType.Integer,
                ApplicationCommandOptionType.Boolean,
                ApplicationCommandOptionType.String,
            }));
            Assert.That(options[1].Autocomplete, Is.True);
            Assert.That((options[2].MinValue, options[2].MaxValue), Is.EqualTo((0d, 10d)));
            Assert.That(options[4].Choices!.Select(c => (c.Name, c.StringValue)), Is.EqualTo(new[] { ("Name", "value") }));
        }
    }

    private static IEnumerable<TestCaseData> BadCommands()
    {
        var option = new ClerkOption("a", "a");
        yield return Case("big letter", new ClerkCommand("Ban", "a"));
        yield return Case("three words", new ClerkCommand("a b c", "a"));
        yield return Case("long name", new ClerkCommand(Long(33), "a"));
        yield return Case("long description", new ClerkCommand("a", Long(101)));
        yield return Case("no description", new ClerkCommand("a", ""));
        yield return Case("twice", new ClerkCommand("a", "a"), new ClerkCommand("a", "a"));
        yield return Case("itself and subcommand", new ClerkCommand("a", "a"), new ClerkCommand("a b", "a"));
        yield return Case("two accesses", new ClerkCommand("a b", "a"), new ClerkCommand("a c", "a") { Access = ClerkCommandAccess.Staff });
        yield return Case("many commands", Enumerable.Range(0, 101).Select(i => new ClerkCommand($"a{i}", "a")).ToArray());
        yield return Case("many subcommands", Enumerable.Range(0, 26).Select(i => new ClerkCommand($"a b{i}", "a")).ToArray());
        yield return Options("many options", Enumerable.Range(0, 26).Select(i => option with { Name = $"a{i}" }).ToArray());
        yield return Options("same option", option, option);
        yield return Options("option with space", option with { Name = "a b" });
        yield return Options("required last", option, option with { Name = "b", Required = true });
        yield return Options("many choices", option with { Choices = Enumerable.Range(0, 26).Select(i => new ClerkChoice($"{i}", $"{i}")).ToArray() });
        yield return Options("choices and suggestions", option with { Choices = [new ClerkChoice("a", "a")], Suggests = true });
        yield return Options("suggested number", option with { Kind = ClerkOptionKind.Number, Suggests = true });
        yield return Options("length", option with { Min = 5, Max = 4 });
        yield return Options("number", option with { Kind = ClerkOptionKind.Number, Min = 5, Max = 4 });

        static TestCaseData Case(string name, params ClerkCommand[] commands) => new TestCaseData([commands]).SetArgDisplayNames(name);

        static TestCaseData Options(string name, params ClerkOption[] options) => Case(name, new ClerkCommand("a", "a") { Options = options });
    }

    [TestCaseSource(nameof(BadCommands))]
    [Description("Commands that Discord would not take are refused.")]
    public void LimitsOfCommands(ClerkCommand[] commands)
    {
        AssertRefused(() => NetCordMapping.ToCommands(commands));
    }

    [Test]
    [Description("There can be 25 suggestions, not more.")]
    public void LimitOfSuggestions()
    {
        var choices = Enumerable.Range(0, 26).Select(i => new ClerkChoice($"Name {i}", $"{i}")).ToList();
        Assert.That(NetCordMapping.ToChoices(choices.Take(25).ToList()), Has.Length.EqualTo(25));
        AssertRefused(() => NetCordMapping.ToChoices(choices));
    }

    #endregion

    #region What comes in

    // Discord sends big numbers as text.
    private static readonly JsonSerializerOptions Reading = new() { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    /// <summary>
    /// Reads an interaction from the JSON that Discord sends, in the way of the library.
    /// </summary>
    private static NetCordClerkInteraction? Read(string json, long permissions = 0)
    {
        var member = $$$"""{"user":{"id":"5","username":"alice"},"roles":["8","9"],"permissions":{{{permissions}}},"joined_at":"2026-01-01T00:00:00Z"}""";
        var all = $$$"""{"id":"3","application_id":"4","token":"key","guild_id":"1","channel":{"id":"6","type":0},"member":{{{member}}},"entitlements":[],{{{json}}}}""";
        var model = JsonSerializer.Deserialize<JsonInteraction>(all, Reading)!;
        return NetCordClerkInteraction.Read(DiscordInteraction.CreateFromJson(model, null, (_, _, _, _, _) => throw new InvalidOperationException(), Rest));
    }

    [Test]
    [Description("A command arrives with its subcommand and all options as text, just as they were typed.")]
    public void ReadCommand()
    {
        var read = Read("""
            "type":2,"data":{"id":"7","type":1,"name":"links","options":[{"name":"add","type":1,"options":[
                {"name":"reason","type":3,"value":"say \"hi\" \\o\/ \u00e4\n[x]"},
                {"name":"plain","type":3,"value":"ä b"},
                {"name":"days","type":4,"value":12},
                {"name":"main","type":5,"value":true},
                {"name":"person","type":6,"value":"1234"}]}]}
            """, (long) Permissions.Administrator)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((read.Id, read.User, read.Channel, read.Message), Is.EqualTo((3ul, 5ul, 6ul, (ulong?) null)));
            Assert.That((read.Kind, read.Route), Is.EqualTo((ClerkInteractionKind.Command, "links add")));
            Assert.That(read.DiscordAdministrator);
            Assert.That(read.Roles, Is.EquivalentTo(new ulong[] { 8, 9 }));
            Assert.That(read.Values, Is.EquivalentTo(new Dictionary<string, string>
            {
                // If only this one is wrong after an update of the library, it unescapes the text itself now: take our own step away.
                ["reason"] = "say \"hi\" \\o/ ä\n[x]",
                ["plain"] = "ä b",
                ["days"] = "12",
                ["main"] = "true",
                ["person"] = "1234",
            }));
        }
    }

    [Test]
    [Description("While somebody types, the bot gets the option and what is in it so far.")]
    public void ReadSuggest()
    {
        var read = Read("""
            "type":4,"data":{"id":"7","type":1,"name":"ban","options":[
                {"name":"days","type":4,"value":12},
                {"name":"player","type":3,"value":"Ali","focused":true}]}
            """, (long) Permissions.ModerateUsers)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That((read.Kind, read.Route, read.Focused), Is.EqualTo((ClerkInteractionKind.Suggest, "ban", "player")));
            Assert.That(read.Values["player"], Is.EqualTo("Ali"));
            Assert.That(read.DiscordAdministrator, Is.False);
        }
    }

    private const string ButtonMessage = """
        "message":{"id":"44","channel_id":"6","content":"","author":{"id":"2","username":"clerk"},"timestamp":"2026-01-01T00:00:00Z",
            "mentions":[],"mention_roles":[],"attachments":[],"embeds":[],"type":0}
        """;

    [Test]
    [Description("Clicks, choices and forms arrive with their id and the message they belong to.")]
    public void ReadClicks()
    {
        var button = Read($$"""{{ButtonMessage}},"type":3,"data":{"component_type":2,"custom_id":"nc:link"}""")!;
        var menu = Read($$"""{{ButtonMessage}},"type":3,"data":{"component_type":3,"custom_id":"nc:pick","values":["a","b"]}""")!;
        var form = Read($$"""
            {{ButtonMessage}},"type":5,"data":{"custom_id":"nc:form","components":[
                {"type":1,"components":[{"type":4,"custom_id":"code","value":"say \"hi\""}]},
                {"type":1,"components":[{"type":4,"custom_id":"why","value":""}]}]}
            """)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That((button.Kind, button.Route, button.Message), Is.EqualTo((ClerkInteractionKind.Button, "nc:link", (ulong?) 44)));
            Assert.That((menu.Kind, menu.Route, menu.Message), Is.EqualTo((ClerkInteractionKind.Menu, "nc:pick", (ulong?) 44)));
            Assert.That(menu.Selected, Is.EqualTo(new[] { "a", "b" }));
            Assert.That((form.Kind, form.Route, form.Message), Is.EqualTo((ClerkInteractionKind.Form, "nc:form", (ulong?) 44)));
            Assert.That(form.Values, Is.EquivalentTo(new Dictionary<string, string> { ["code"] = "say \"hi\"" }));
        }
    }

    private static RestMessage Written(string author = "", string rest = "\"type\":0", string content = "")
    {
        var json = $$$"""
            {"id":"175928847299117063","channel_id":"6","content":{{{JsonSerializer.Serialize(content)}}},"timestamp":"2026-01-01T00:00:00Z",
            "author":{"id":"5","username":"alice"{{{author}}}},"mention_roles":[],"embeds":[],
            "mentions":[{"id":"10","username":"bob","global_name":"Bob"},{"id":"11","username":"carol","member":{"nick":"Caz","roles":[],"joined_at":"2026-01-01T00:00:00Z"}}],
            "attachments":[],{{{rest}}}}
            """;
        return new RestMessage(JsonSerializer.Deserialize<JsonMessage>(json, Reading)!, Rest);
    }

    [Test]
    [Description("Only what people write counts, not bots, webhooks or Discord's own lines.")]
    public void OnlyPeople()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(NetCordMapping.IsFromPerson(Written()));
            Assert.That(NetCordMapping.IsFromPerson(Written(rest: "\"type\":19")), "An answer to another message.");
            Assert.That(NetCordMapping.IsFromPerson(Written(author: ",\"bot\":true")), Is.False);
            Assert.That(NetCordMapping.IsFromPerson(Written(rest: "\"type\":0,\"webhook_id\":\"3\"")), Is.False);
            Assert.That(NetCordMapping.IsFromPerson(Written(rest: "\"type\":18")), Is.False, "\"Started a thread\".");
            Assert.That(NetCordMapping.IsFromPerson(Written(author: ",\"bot\":true", rest: "\"type\":19")), Is.False);
        }
    }

    [Test]
    [Description("A message keeps its text and its line breaks, and the names of the people in it come along.")]
    public void ReadMessage()
    {
        var read = NetCordMapping.FromMessage(Written(content: "one\ntwo <@10>"), null);
        var sticker = NetCordMapping.FromMessage(Written(rest: """ "type":0,"sticker_items":[{"id":"3","name":"a","format_type":1}] """), null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That((read.Channel, read.User, read.Text, read.HasAttachments), Is.EqualTo((6ul, 5ul, "one\ntwo <@10>", false)));
            Assert.That(read.Time.UtcDateTime.Year, Is.EqualTo(2016));
            Assert.That(read.Names, Is.EquivalentTo(new Dictionary<ulong, string> { [10] = "Bob", [11] = "Caz" }));
            Assert.That(sticker.HasAttachments);
        }
    }

    #endregion

    #region Rights and tags

    private static Dictionary<ulong, PermissionOverwrite> Exceptions(params (ulong Id, PermissionOverwriteType Type, Permissions Allowed, Permissions Denied)[] all)
    {
        return all.ToDictionary(e => e.Id,
            e => new PermissionOverwrite(new JsonPermissionOverwrite { Id = e.Id, Type = e.Type, Allowed = e.Allowed, Denied = e.Denied }));
    }

    [Test]
    [Description("Exceptions of a channel count in Discord's order: everybody, then roles, then the person.")]
    public void RightsInChannel()
    {
        const Permissions server = Permissions.ViewChannel | Permissions.SendMessages;
        const PermissionOverwriteType role = PermissionOverwriteType.Role;
        const PermissionOverwriteType user = PermissionOverwriteType.User;
        const Permissions none = default;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rights([5], server), Is.EqualTo(ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages));
            Assert.That(Rights([5], server, (Guild, role, none, Permissions.SendMessages)), Is.EqualTo(ClerkPermissions.ViewChannel));
            Assert.That(Rights([5], server, (Guild, role, none, Permissions.SendMessages), (5, role, Permissions.SendMessages, none)),
                Is.EqualTo(ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages));
            Assert.That(Rights([5], server, (6, role, none, Permissions.SendMessages)),
                Is.EqualTo(ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages), "A role that it does not have.");
            Assert.That(Rights([5, 6], server, (5, role, none, Permissions.SendMessages), (6, role, Permissions.SendMessages, none)),
                Is.EqualTo(ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages), "One role allows it.");
            Assert.That(Rights([5], server, (5, role, Permissions.SendMessages, none), (Bot, user, none, Permissions.SendMessages)),
                Is.EqualTo(ClerkPermissions.ViewChannel), "The person comes last.");
            Assert.That(Rights([5], server, (Guild, role, none, Permissions.ViewChannel)), Is.EqualTo(ClerkPermissions.None), "Out of sight.");
            Assert.That(Rights([5], Permissions.Administrator, (Guild, role, none, Permissions.ViewChannel)), Is.EqualTo(All));
        }

        return;

        static ClerkPermissions Rights(ulong[] roles, Permissions server, params (ulong, PermissionOverwriteType, Permissions, Permissions)[] exceptions)
        {
            return NetCordMapping.FromRights(NetCordMapping.ChannelRights(Guild, Bot, roles, server, Exceptions(exceptions)));
        }
    }

    private static ClerkPermissions All => Enum.GetValues<ClerkPermissions>().Aggregate((a, b) => a | b);

    [Test]
    [Description("The rights on the server are those of everybody and of the roles together.")]
    public void RightsOnServer()
    {
        Role[] roles = [Role(Guild, Permissions.ViewChannel), Role(5, Permissions.ManageRoles), Role(6, Permissions.ManageThreads)];
        Assert.That(NetCordMapping.ServerRights(Guild, [5], roles), Is.EqualTo(Permissions.ViewChannel | Permissions.ManageRoles));

        static Role Role(ulong id, Permissions rights) => new(new JsonRole { Id = id, Name = "Role", Permissions = rights }, Guild, Rest);
    }

    [Test]
    [Description("New tags are added to those that a forum has, which keep their number and picture.")]
    public void Tags()
    {
        ForumTag[] old = [new(new JsonForumTag { Id = 9, Name = "Open", EmojiName = "x", Moderated = false })];
        Assert.That(NetCordMapping.AddTags(old, ["open"]), Is.Null);
        Assert.That(NetCordMapping.FindTag(old, "Closed"), Is.Null);

        var all = NetCordMapping.AddTags(old, ["Open", "Closed", "closed"])!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(all.Select(t => (t.Id, t.Name, t.Moderated, t.EmojiName)),
                Is.EqualTo(new[] { ((ulong?) 9, "Open", (bool?) false, "x"), (null, "Closed", true, null) }));
            Assert.That(NetCordMapping.FindTag(old, "OPEN"), Is.EqualTo(9));
        }

        AssertRefused(() => NetCordMapping.AddTags(old, Enumerable.Range(0, 20).Select(i => $"{i}").ToList()));
        AssertRefused(() => NetCordMapping.AddTags(old, [Long(21)]));
    }

    #endregion

    #region Errors

    [TestCase(HttpStatusCode.NotFound, 10008, ClerkErrorKind.Gone)]
    [TestCase(HttpStatusCode.NotFound, 10062, ClerkErrorKind.Gone)]
    [TestCase(HttpStatusCode.Unauthorized, 50027, ClerkErrorKind.Gone)]
    [TestCase(HttpStatusCode.Forbidden, 50013, ClerkErrorKind.Forbidden)]
    [TestCase(HttpStatusCode.TooManyRequests, null, ClerkErrorKind.RateLimited)]
    [TestCase(HttpStatusCode.BadGateway, null, ClerkErrorKind.Unreachable)]
    [TestCase(HttpStatusCode.BadRequest, 50035, ClerkErrorKind.Rejected)]
    [Description("Each answer of Discord becomes the kind of error that the outbox goes by.")]
    public void ErrorsOfDiscord(HttpStatusCode status, int? code, ClerkErrorKind kind)
    {
        var error = code is { } number ? new RestException(status, null, new RestError(number, "Text", null)) : new RestException(status, null);
        Assert.That(NetCordMapping.ToError(error).Kind, Is.EqualTo(kind));
    }

    [Test]
    [Description("Errors on the way to Discord can be tried again, others can't.")]
    public void ErrorsOnTheWay()
    {
        var own = new ClerkException(ClerkErrorKind.Gone, "Own");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(NetCordMapping.ToError(new HttpRequestException()).Kind, Is.EqualTo(ClerkErrorKind.Unreachable));
            Assert.That(NetCordMapping.ToError(new IOException()).Kind, Is.EqualTo(ClerkErrorKind.Unreachable));
            Assert.That(NetCordMapping.ToError(new System.Threading.Tasks.TaskCanceledException()).Kind, Is.EqualTo(ClerkErrorKind.Unreachable));
            Assert.That(NetCordMapping.ToError(new ArgumentException()).Kind, Is.EqualTo(ClerkErrorKind.Rejected));
            Assert.That(NetCordMapping.ToError(own), Is.SameAs(own));
        }
    }

    [Test]
    [Description("The key for an answer stands in the address of the request. It must not get into the log.")]
    public void KeysStayOutOfLog()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(NetCordRestLogger.Clean("limit for route 'POST /interactions/12/secret/callback'. Retry."),
                Is.EqualTo("limit for route 'POST /interactions/12/.../callback'. Retry."));
            Assert.That(NetCordRestLogger.Clean("'PATCH /webhooks/12/secret/messages/@original'"), Is.EqualTo("'PATCH /webhooks/12/.../messages/@original'"));
            Assert.That(NetCordRestLogger.Clean("'POST /webhooks/12/secret'"), Is.EqualTo("'POST /webhooks/12/...'"));
            Assert.That(NetCordRestLogger.Clean("'POST /channels/12/messages'"), Is.EqualTo("'POST /channels/12/messages'"));
        }
    }

    #endregion
}
