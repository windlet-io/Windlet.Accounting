using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class RemoveMemberMapper
{
    public Uri Schema => new("remove-member/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<RemoveMember>(request, Schema, nameof(RemoveMemberMapper));
}
