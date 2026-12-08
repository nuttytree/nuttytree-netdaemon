using NetDaemon.HassModel.Entities;

namespace NuttyTree.NetDaemon.Infrastructure.Extensions;

public static class EntityExtensions
{
    public static ServiceTarget ToServiceTarget(this Entity entity)
    {
        ArgumentNullException.ThrowIfNull(entity, nameof(entity));

        return new ServiceTarget { EntityIds = new[] { entity.EntityId } };
    }
}
