using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class CloseWorkspaceMapper
{
    public Uri Schema => new("close-workspace/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<CloseWorkspace>(request, Schema, nameof(CloseWorkspaceMapper));
}
