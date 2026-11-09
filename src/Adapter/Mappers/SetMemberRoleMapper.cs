using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class SetMemberRoleMapper
{
    public Uri Schema => new("set-member-role/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<SetMemberRole>(request, Schema, nameof(SetMemberRoleMapper));
}
