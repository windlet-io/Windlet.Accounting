using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class CreateWorkspaceMapper
{
    public Uri Schema => new("create-workspace/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<CreateWorkspace>(request, Schema, nameof(CreateWorkspaceMapper));
}
