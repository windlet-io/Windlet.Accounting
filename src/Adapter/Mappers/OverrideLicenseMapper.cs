using System.Text.Json;
using CloudEventData;
using Domain;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class OverrideLicenseMapper
{
    public Uri Schema => new Uri("override-license/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => new Uri("accounting", UriKind.RelativeOrAbsolute);

    private readonly List<string> _dataContentTypes = new List<string> { "application/json", "application/cloudevents+json" };

    public Command Map(CloudEventRequest request)
    {
        Ensure.NotNull(request, nameof(request));
        if (!_dataContentTypes.Contains(request.DataContentType))
            throw new ArgumentException($"While running Map in '{nameof(OverrideLicenseMapper)}' I can't recognize the DataContentType:{request.DataContentType}");
        if (!request.DataSchema.Equals(Schema) || !request.Source.Equals(Source))
            throw new ArgumentException($"While running Map in '{nameof(OverrideLicenseMapper)}' I can't recognize the data (DataSchema:{request.DataSchema};Source:{request.Source})");
        OverrideLicense cmd = JsonSerializer.Deserialize<OverrideLicense>(request.Data.ToString());

        cmd.Metadata = new Dictionary<string, string>
        {
            {"$correlationId", cmd.UserId},
            {"source", request.Source.ToString()},
            {"$applies", request.Time.ToString("O")},
            {"cloudrequest-id", request.Id},
            {"schema", request.DataSchema.ToString()},
            {"content-type", request.DataContentType},
            {"command-type", request.Type},
            {"tenant-id", cmd.UserId}
        };
        return cmd;
    }
}
