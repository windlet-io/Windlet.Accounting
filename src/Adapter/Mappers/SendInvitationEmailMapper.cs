using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class SendInvitationEmailMapper
{
    public Uri Schema => new("send-invitation-email/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<SendInvitationEmail>(request, Schema, nameof(SendInvitationEmailMapper));
}
