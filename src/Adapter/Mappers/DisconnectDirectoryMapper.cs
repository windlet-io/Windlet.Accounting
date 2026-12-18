using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class DisconnectDirectoryMapper
{
    public Uri Schema => new("disconnect-directory/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<DisconnectDirectory>(request, Schema, nameof(DisconnectDirectoryMapper));
}
