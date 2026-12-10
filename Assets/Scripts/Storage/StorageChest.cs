using PalBaseMVP.Core;

namespace PalBaseMVP.Storage
{
    /// <summary>通用储物箱：接受所有资源，是基地共享仓库的物理载体。</summary>
    public class StorageChest : StorageContainerBase
    {
        public override bool Accepts(ResourceType type)
        {
            return true;
        }
    }
}
