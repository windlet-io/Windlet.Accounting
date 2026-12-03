using System.Text.Json;
using System.Text.Json.Nodes;
using Adapter;
using Microsoft.Extensions.Logging.Abstractions;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// The command catalogue (Adapter/Schemas): one schema per command the Worker maps, in the shape of Windlet.Api's, that
/// every payload sample satisfies and that the Worker refuses a payload by name against.
/// </summary>
public class SchemaCatalogueTests
{
    private static readonly string[] Scopes = ["platform", "tenant", "admin"];
    private static readonly string[] WorkspaceLanes = ["personal", "owner", "workspace", "workspace-owner"];
    private static readonly string SchemasRoot = Path.Combine(AppContext.BaseDirectory, "Schemas");
    private static readonly string SamplesRoot = Path.Combine(AppContext.BaseDirectory, "PayloadSamples");

    private static IEnumerable<string> SchemaFiles => Directory.EnumerateFiles(SchemasRoot, "schema.json", SearchOption.AllDirectories);
    private static string SchemaIdOf(string file) =>
        $"{Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(file)!)!)}/{Path.GetFileName(Path.GetDirectoryName(file)!)}";

    private static IEnumerable<string> MapperSchemaIds =>
        typeof(Worker).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.Namespace == "Adapter.Mappers")
            .Select(t => t.GetProperty("Schema")!.GetValue(Activator.CreateInstance(t))!.ToString()!);

    [Test]
    public void Every_mapper_has_a_schema_and_every_schema_a_mapper()
    {
        var schemas = SchemaFiles.Select(SchemaIdOf).Order().ToList();
        var mappers = MapperSchemaIds.Order().ToList();
        Assert.That(schemas, Is.EqualTo(mappers), "a command exists only when it has a schema, and a schema only for a command the Worker handles");
        Assert.That(schemas, Has.Count.EqualTo(43));
        Assert.That(SchemaCatalogue.FromDirectory().Ids.Order(), Is.EqualTo(schemas));
    }

    [Test]
    public void Every_schema_is_in_the_shape_of_the_api_catalogue()
    {
        foreach (var file in SchemaFiles)
        {
            var schema = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            var id = SchemaIdOf(file);
            Assert.Multiple(() =>
            {
                Assert.That(schema["$schema"]?.GetValue<string>(), Is.EqualTo("https://json-schema.org/draft/2020-12/schema"), id);
                Assert.That(schema["title"]?.GetValue<string>(), Is.Not.Empty, $"{id}: a title, the command's type");
                Assert.That(schema["description"]?.GetValue<string>(), Does.Contain("Produces:"), $"{id}: a description an agent can act on, naming the events");
                Assert.That(schema["type"]?.GetValue<string>(), Is.EqualTo("object"), id);
                Assert.That(schema["additionalProperties"]?.GetValue<bool>(), Is.False, $"{id}: nothing unnamed goes through");
                Assert.That(schema["required"]?.AsArray(), Is.Not.Empty, id);
                Assert.That(schema["x-source"]?.GetValue<string>(), Is.EqualTo("accounting"), id);
                Assert.That(Scopes, Does.Contain(schema["x-scope"]?.GetValue<string>()), $"{id}: x-scope is the gate");
                if (schema["x-sender"] is { } sender)
                    Assert.That(sender.GetValue<string>(), Is.EqualTo("person"), $"{id}: only the signed-in person, when x-sender is given");
                if (schema["x-workspace"] is { } lane)
                    Assert.That(WorkspaceLanes, Does.Contain(lane.GetValue<string>()), $"{id}: x-workspace is where it may be sent");
            });
            var mapperType = typeof(Worker).Assembly.GetTypes().Single(t => t.Namespace == "Adapter.Mappers" && t.Name == schema["title"]!.GetValue<string>() + "Mapper");
            Assert.That(mapperType.GetProperty("Schema")!.GetValue(Activator.CreateInstance(mapperType))!.ToString(), Is.EqualTo(id), "the title is the command the mapper maps");
        }
    }

    [Test]
    public void The_persons_own_acts_are_sent_by_the_person_and_the_platforms_by_the_platform()
    {
        var bySender = SchemaFiles.ToDictionary(SchemaIdOf, f => JsonNode.Parse(File.ReadAllText(f))!["x-sender"]?.GetValue<string>());
        var byScope = SchemaFiles.ToDictionary(SchemaIdOf, f => JsonNode.Parse(File.ReadAllText(f))!["x-scope"]!.GetValue<string>());
        Assert.Multiple(() =>
        {
            foreach (var person in new[] { "close-account/1.0", "generate-api-key/1.0", "approve-registration/1.0", "deny-registration/1.0", "approve-admin-registration/1.0", "deny-admin-registration/1.0" })
                Assert.That(bySender[person], Is.EqualTo("person"), person);
            foreach (var platform in new[] { "onboard-individual/1.0", "request-registration/1.0", "claim-registration/1.0", "request-admin-registration/1.0", "claim-admin-registration/1.0", "send-support-reply-email/1.0", "send-idle-node-email/1.0", "record-cash-bought/1.0", "record-cash-taken-back/1.0", "record-cash-restored/1.0", "draw-cash/1.0" })
                Assert.That((byScope[platform], bySender[platform]), Is.EqualTo(("platform", (string?)null)), platform);
            foreach (var admin in new[] { "approve-admin-registration/1.0", "deny-admin-registration/1.0", "revoke-admin-key/1.0", "submit-support-reply/1.0", "set-platform-setting/1.0", "grant-cash/1.0", "refund-cash/1.0" })
                Assert.That(byScope[admin], Is.EqualTo("admin"), admin);
        });
    }

    [Test]
    public void Every_payload_sample_is_what_its_schema_allows()
    {
        var catalogue = SchemaCatalogue.FromDirectory();
        var samples = Directory.EnumerateFiles(SamplesRoot, "*.json").ToList();
        Assert.That(samples, Is.Not.Empty);
        Assert.Multiple(() =>
        {
            foreach (var sample in samples)
            {
                var envelope = JsonNode.Parse(File.ReadAllText(sample))!.AsObject();
                var schema = envelope["dataSchema"]!.GetValue<string>();
                Assert.That(catalogue.Has(schema), Is.True, $"{Path.GetFileName(sample)}: {schema} is not in the catalogue");
                var data = envelope["data"]!.AsObject();
                data.Remove(Sender.IdField);
                data.Remove(Sender.KindField);
                Assert.That(catalogue.Validate(schema, data.ToJsonString()), Is.Null, $"{Path.GetFileName(sample)}, its sender lifted as the Worker lifts it");
            }
        });
    }

    [Test]
    public void A_payload_the_schema_refuses_is_refused_by_name_and_nothing_is_stored()
    {
        var repo = new InMemoryDomainRepository();
        var sut = new Worker(repo, new WorkerOptions(), NullLogger.Instance, SchemaCatalogue.FromDirectory());

        var noName = Helpers.BuildCloudRequest("./PayloadSamples/create-workspace.json", new Dictionary<string, dynamic?> { ["Name"] = null }, DateTime.UtcNow);
        var refusal = Assert.Throws<ArgumentException>(() => sut.Process(noName));
        Assert.That(refusal!.Message, Does.Contain("create-workspace/1.0").And.Contain("Name"));

        var unnamed = Helpers.BuildCloudRequest("./PayloadSamples/set-billing-identity.json", new Dictionary<string, dynamic?> { ["Plan"] = "pro" }, DateTime.UtcNow);
        Assert.That(Assert.Throws<ArgumentException>(() => sut.Process(unnamed))!.Message, Does.Contain("Plan"), "nothing unnamed goes through");

        var notJson = Helpers.BuildCloudRequest("./PayloadSamples/close-account.json");
        notJson.Data = "{not json";
        Assert.That(Assert.Throws<ArgumentException>(() => sut.Process(notJson))!.Message, Does.Contain("not JSON"));

        Assert.That(repo.EventStore, Is.Empty);

        // The same payloads, whole, go through: the refusal was the payload's, not the catalogue's.
        sut.Process(Helpers.BuildCloudRequest("./PayloadSamples/create-workspace.json"));
        Assert.That(repo.EventStore, Has.Count.EqualTo(1));
    }

    [Test]
    public void Blank_text_and_an_email_that_is_not_one_are_refused_by_the_schema_by_name_never_dropped_in_silence()
    {
        // What the aggregates would drop silently, the schema refuses first, naming the field: the person gets the 400, not a created
        // workspace that was never written.
        var catalogue = SchemaCatalogue.FromDirectory();
        var refused = new (string sample, string field, dynamic? value)[]
        {
            ("create-workspace", "Name", "   "), ("create-workspace", "TenantId", "  "),
            ("invite-member", "Email", "maria at acme"), ("invite-member", "TenantId", " "), ("remove-member", "MemberId", " "), ("hand-over-workspace", "NewOwnerId", " "),
            ("accept-invitation", "InvitationId", "not-a-uuid"), ("decline-invitation", "InvitationId", "not-a-uuid"), ("cancel-invitation", "InvitationId", "not-a-uuid"),
            ("set-billing-identity", "LegalName", " "), ("set-billing-identity", "BillingEmail", "ada"), ("set-billing-identity", "AddressLines", new List<string>()),
            ("submit-feedback-1_0", "Message", "   "), ("submit-feedback-1_0", "FeedbackId", "not-a-uuid"), ("submit-feedback-1_0", "Page", "/accounts?token=x"), ("submit-support-reply", "Message", " "), ("submit-support-reply", "ReplyId", "not-a-uuid"), ("send-support-reply-email", "ReplyId", "not-a-uuid"),
            ("request-registration", "AgentLabel", "     "), ("claim-registration", "KeyLabel", " "), ("close-account", "TenantId", " "),
        };
        Assert.Multiple(() =>
        {
            foreach (var (sample, field, value) in refused)
            {
                var request = Helpers.BuildCloudRequest($"./PayloadSamples/{sample}.json", new Dictionary<string, dynamic?> { [field] = value }, DateTime.UtcNow);
                var refusal = catalogue.Validate(request.DataSchema.ToString(), request.Data.ToString()!);
                Assert.That(refusal, Is.Not.Null.And.Contain(field), $"{sample}: {field} = '{value}'");
            }
        });
    }

    [Test]
    public void A_schema_the_catalogue_does_not_hold_is_the_mappers_refusal_not_the_catalogues()
    {
        var catalogue = SchemaCatalogue.FromDirectory();
        Assert.That(catalogue.Validate("renew-license/1.0", JsonSerializer.Serialize(new { UserId = "x" })), Is.Null, "an unknown schema validates nothing");
        var sut = new Worker(new InMemoryDomainRepository(), new WorkerOptions(), NullLogger.Instance, catalogue);
        var carved = Helpers.BuildCloudRequest("./PayloadSamples/close-account.json");
        carved.DataSchema = new Uri("renew-license/1.0", UriKind.RelativeOrAbsolute);
        Assert.That(Assert.Throws<Exception>(() => sut.Process(carved))!.Message, Does.Contain("can't find a mapper"), "a carved command is nobody's");
    }
}
