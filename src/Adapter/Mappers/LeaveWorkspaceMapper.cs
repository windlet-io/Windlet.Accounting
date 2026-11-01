using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class LeaveWorkspaceMapper
{
    public Uri Schema => new("leave-workspace/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<LeaveWorkspace>(request, Schema, nameof(LeaveWorkspaceMapper));
}
