using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class AcceptInvitationMapper
{
    public Uri Schema => new("accept-invitation/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<AcceptInvitation>(request, Schema, nameof(AcceptInvitationMapper));
}
