using System.Text.Json;
using CloudEventData;
using Domain;
using Domain.Commands;
using Domain.Services;
using Evento;

namespace Adapter;

/// <summary>
/// The shared mapping of the workspace commands (behavioralstate/spec#200). It lives outside Adapter.Mappers on purpose: the
/// Worker instantiates every class of that namespace as a mapper. The workspace's id is the command's CorrelationId, minted by
/// the edge: the stream is keyed on it in its canonical lower case, and every event is stamped with the WORKSPACE as its
/// tenant-id, whatever route the command came in on (create and accept arrive on a person's own route): the workspace's
/// partition is where the projector folds its people, and who acted is in the event itself. An id the edge did not mint
/// (missing, or not a UUID) is the message's fault, refused by name: there is no stream to put it on.
/// </summary>
public static class WorkspaceMapping
{
    private static readonly string[] DataContentTypes = ["application/json", "application/cloudevents+json"];
    public static readonly Uri Source = new("accounting", UriKind.RelativeOrAbsolute);

    public static T Map<T>(CloudEventRequest request, Uri schema, string mapperName) where T : Command, IWorkspaceCommand
    {
        Ensure.NotNull(request, nameof(request));
        if (!DataContentTypes.Contains(request.DataContentType))
            throw new ArgumentException($"While running Map in '{mapperName}' I can't recognize the DataContentType:{request.DataContentType}");
        if (!request.DataSchema.Equals(schema) || !request.Source.Equals(Source))
            throw new ArgumentException($"While running Map in '{mapperName}' I can't recognize the data (DataSchema:{request.DataSchema};Source:{request.Source})");
        var cmd = JsonSerializer.Deserialize<T>(request.Data.ToString()!)
            ?? throw new ArgumentException($"'{mapperName}' could not deserialize the payload");
        var workspace = Workspaces.CanonicalId(cmd.CorrelationId)
            ?? throw new ArgumentException($"'{mapperName}' refused the payload: CorrelationId must be the workspace's id the platform minted, a UUID; send the command through the edge, which writes it");
        cmd.Metadata = new Dictionary<string, string>
        {
            {"$correlationId", workspace},
            {"source", request.Source.ToString()},
            {"$applies", request.Time.ToString("O")},
            {"cloudrequest-id", request.Id},
            {"schema", request.DataSchema.ToString()},
            {"content-type", request.DataContentType},
            {"command-type", request.Type},
            {"tenant-id", workspace}
        };
        return cmd;
    }
}
