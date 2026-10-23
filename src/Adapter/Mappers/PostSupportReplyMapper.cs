using System.Text.Json;
using CloudEventData;
using Domain;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class PostSupportReplyMapper
{
    public Uri Schema => new Uri("post-support-reply/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => new Uri("accounting", UriKind.RelativeOrAbsolute);

    private readonly List<string> _dataContentTypes = new List<string> { "application/json", "application/cloudevents+json" };

    public Command Map(CloudEventRequest request)
    {
        Ensure.NotNull(request, nameof(request));
        if (!_dataContentTypes.Contains(request.DataContentType))
            throw new ArgumentException($"While running Map in '{nameof(PostSupportReplyMapper)}' I can't recognize the DataContentType:{request.DataContentType}");
        if (!request.DataSchema.Equals(Schema) || !request.Source.Equals(Source))
            throw new ArgumentException($"While running Map in '{nameof(PostSupportReplyMapper)}' I can't recognize the data (DataSchema:{request.DataSchema};Source:{request.Source})");
        PostSupportReply cmd = JsonSerializer.Deserialize<PostSupportReply>(request.Data.ToString());

        // TenantId is the USER being replied to — the stream key, exactly as SubmitFeedback does.
        // The replier's identity travels in AuthorEmail, never in the stream key.
        cmd.Metadata = new Dictionary<string, string>
        {
            {"$correlationId", cmd.TenantId},
            {"source", request.Source.ToString()},
            {"$applies", request.Time.ToString("O")},
            {"cloudrequest-id", request.Id},
            {"schema", request.DataSchema.ToString()},
            {"content-type", request.DataContentType},
            {"command-type", request.Type },
            {"tenant-id", cmd.TenantId}
        };
        return cmd;
    }
}
