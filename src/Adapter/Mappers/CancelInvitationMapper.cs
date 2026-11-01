using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class CancelInvitationMapper
{
    public Uri Schema => new("cancel-invitation/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<CancelInvitation>(request, Schema, nameof(CancelInvitationMapper));
}
