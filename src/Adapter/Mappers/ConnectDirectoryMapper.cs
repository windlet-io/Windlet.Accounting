using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class ConnectDirectoryMapper
{
    public Uri Schema => new("connect-directory/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<ConnectDirectory>(request, Schema, nameof(ConnectDirectoryMapper));
}
