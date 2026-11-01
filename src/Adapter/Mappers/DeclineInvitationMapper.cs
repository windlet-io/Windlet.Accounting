using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class DeclineInvitationMapper
{
    public Uri Schema => new("decline-invitation/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<DeclineInvitation>(request, Schema, nameof(DeclineInvitationMapper));
}
