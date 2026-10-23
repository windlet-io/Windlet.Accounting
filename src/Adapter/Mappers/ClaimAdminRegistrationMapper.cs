using System.Text.Json;
using CloudEventData;
using Domain;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

/// <summary>Sent by the token endpoint after minting an admin key — carries the hash, never the key. No tenant-id: the key is an administrator's.</summary>
public class ClaimAdminRegistrationMapper
{
    public Uri Schema => new("claim-admin-registration/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => new("accounting", UriKind.RelativeOrAbsolute);
    private readonly List<string> _dataContentTypes = ["application/json", "application/cloudevents+json"];

    public Command Map(CloudEventRequest request)
    {
        Ensure.NotNull(request, nameof(request));
        if (!_dataContentTypes.Contains(request.DataContentType))
            throw new ArgumentException($"While running Map in '{nameof(ClaimAdminRegistrationMapper)}' I can't recognize the DataContentType:{request.DataContentType}");
        if (!request.DataSchema.Equals(Schema) || !request.Source.Equals(Source))
            throw new ArgumentException($"While running Map in '{nameof(ClaimAdminRegistrationMapper)}' I can't recognize the data (DataSchema:{request.DataSchema};Source:{request.Source})");
        var cmd = JsonSerializer.Deserialize<ClaimAdminRegistration>(request.Data.ToString()!)
                  ?? throw new ArgumentException($"'{nameof(ClaimAdminRegistrationMapper)}' could not deserialize the payload");
        cmd.Metadata = new Dictionary<string, string>
        {
            {"$correlationId", cmd.CorrelationId},
            {"source", request.Source.ToString()},
            {"$applies", request.Time.ToString("O")},
            {"cloudrequest-id", request.Id},
            {"schema", request.DataSchema.ToString()},
            {"content-type", request.DataContentType},
            {"command-type", request.Type}
        };
        return cmd;
    }
}
