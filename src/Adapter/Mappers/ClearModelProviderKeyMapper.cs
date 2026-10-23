using System.Text.Json;
using CloudEventData;
using Domain;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class ClearModelProviderKeyMapper
{
    public Uri Schema => new Uri("clear-model-provider-key/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => new Uri("accounting", UriKind.RelativeOrAbsolute);

    private readonly List<string> _dataContentTypes = new List<string> { "application/json", "application/cloudevents+json" };

    public Command Map(CloudEventRequest request)
    {
        Ensure.NotNull(request, nameof(request));
        if (!_dataContentTypes.Contains(request.DataContentType))
            throw new ArgumentException($"While running Map in '{nameof(ClearModelProviderKeyMapper)}' I can't recognize the DataContentType:{request.DataContentType}");
        if (!request.DataSchema.Equals(Schema) || !request.Source.Equals(Source))
            throw new ArgumentException($"While running Map in '{nameof(ClearModelProviderKeyMapper)}' I can't recognize the data (DataSchema:{request.DataSchema};Source:{request.Source})");
        ClearModelProviderKey cmd = JsonSerializer.Deserialize<ClearModelProviderKey>(request.Data.ToString())
            ?? throw new ArgumentException($"'{nameof(ClearModelProviderKeyMapper)}' could not deserialize the payload");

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
