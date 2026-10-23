//using Adapter;
//using Evento;
//using Evento.Repository.Grpc;

//namespace Host;

//public class DomainRepositoryProvider : IDomainRepositoryProvider
//{
//    private readonly Settings _settings;

//    public DomainRepositoryProvider(Settings settings)
//    {
//        _settings = settings;
//    }

//    public IDomainRepository GetRepository<T>() where T : AggregateBase
//    {
//        return typeof(T).Name switch
//        {
//            _ => BuildDomainRepository(_settings)
//        };
//    }

//    private static IDomainRepository BuildDomainRepository(Settings settings)
//    {
//        var eventStoreClient = SharedKurrentDbClient.BuildClient(settings);
//        return new EventStoreDomainRepository(settings.EventCategory, eventStoreClient);
//    }
//}