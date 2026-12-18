using CloudEventData;
using Domain.Commands;
using Evento;

namespace Adapter.Mappers;

public class AdmitMemberMapper
{
    public Uri Schema => new("admit-member/1.0", UriKind.RelativeOrAbsolute);
    public Uri Source => WorkspaceMapping.Source;

    public Command Map(CloudEventRequest request) => WorkspaceMapping.Map<AdmitMember>(request, Schema, nameof(AdmitMemberMapper));
}
