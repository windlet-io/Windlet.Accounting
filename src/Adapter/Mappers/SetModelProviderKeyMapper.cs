using System.Text.Json;
using CloudEventData;
using Domain;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class SetModelProviderKeyMapper
{
    public Uri Schema => new Uri("set-model-provider-key/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => new Uri("accounting", UriKind.RelativeOrAbsolute);

    private readonly List<string> _dataContentTypes = new List<string> { "application/json", "application/cloudevents+json" };

    public Command Map(CloudEventRequest request)
    {
        Ensure.NotNull(request, nameof(request));
        if (!_dataContentTypes.Contains(request.DataContentType))
            throw new ArgumentException($"While running Map in '{nameof(SetModelProviderKeyMapper)}' I can't recognize the DataContentType:{request.DataContentType}");
        if (!request.DataSchema.Equals(Schema) || !request.Source.Equals(Source))
            throw new ArgumentException($"While running Map in '{nameof(SetModelProviderKeyMapper)}' I can't recognize the data (DataSchema:{request.DataSchema};Source:{request.Source})");
        SetModelProviderKey cmd = JsonSerializer.Deserialize<SetModelProviderKey>(request.Data.ToString())
            ?? throw new ArgumentException($"'{nameof(SetModelProviderKeyMapper)}' could not deserialize the payload");

        cmd.Metadata = new Dictionary<string, string>
        {
            {"$correlationId", cmd.TenantId},
            {"source", request.Source.ToString()},
            {"$applies", request.Time.ToString("O")},
            {"cloudrequest-id", request.Id},
            {"schema", request.DataSchema.ToString()},
            {"content-type", request.DataContentType},
            {"command-type", request.Type},
            {"tenant-id", cmd.TenantId}
        };

        return cmd;
    }
}
