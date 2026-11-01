using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class HandOverWorkspaceMapper
{
    public Uri Schema => new("hand-over-workspace/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<HandOverWorkspace>(request, Schema, nameof(HandOverWorkspaceMapper));
}
