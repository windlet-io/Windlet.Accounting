using System.Text.Json;
using CloudEventData;
using Domain;
using Domain.Commands;
using Domain.Services;
using Evento;

namespace Adapter.Mappers;

/// <summary>
/// The organisation's id is the command's CorrelationId, minted by the edge: the stream is keyed on it in its canonical lower
/// case, and tenant-id is the organisation's own partition, whatever route the command came in on (the creator's). An id the
/// edge did not mint (missing, or not a UUID) is the message's fault, refused by name: there is no stream to put it on.
/// </summary>
public class CreateOrganisationMapper
{
    public Uri Schema => new("create-organisation/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => new("accounting", UriKind.RelativeOrAbsolute);

    private readonly List<string> _dataContentTypes = ["application/json", "application/cloudevents+json"];

    public Command Map(CloudEventRequest request)
    {
        Ensure.NotNull(request, nameof(request));
        if (!_dataContentTypes.Contains(request.DataContentType))
            throw new ArgumentException($"While running Map in '{nameof(CreateOrganisationMapper)}' I can't recognize the DataContentType:{request.DataContentType}");
        if (!request.DataSchema.Equals(Schema) || !request.Source.Equals(Source))
            throw new ArgumentException($"While running Map in '{nameof(CreateOrganisationMapper)}' I can't recognize the data (DataSchema:{request.DataSchema};Source:{request.Source})");
        var cmd = JsonSerializer.Deserialize<CreateOrganisation>(request.Data.ToString()!)
            ?? throw new ArgumentException($"'{nameof(CreateOrganisationMapper)}' could not deserialize the payload");

        var organisationId = Organisations.CanonicalId(cmd.CorrelationId)
            ?? throw new ArgumentException($"'{nameof(CreateOrganisationMapper)}' refused the payload: CorrelationId must be the organisation's id the platform minted, a UUID; send the command through the edge, which writes it");
        cmd.Metadata = new Dictionary<string, string>
        {
            {"$correlationId", organisationId},
            {"source", request.Source.ToString()},
            {"$applies", request.Time.ToString("O")},
            {"cloudrequest-id", request.Id},
            {"schema", request.DataSchema.ToString()},
            {"content-type", request.DataContentType},
            {"command-type", request.Type},
            {"tenant-id", organisationId}
        };
        return cmd;
    }
}
