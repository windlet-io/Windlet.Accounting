using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class InviteMemberMapper
{
    public Uri Schema => new("invite-member/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<InviteMember>(request, Schema, nameof(InviteMemberMapper));
}
