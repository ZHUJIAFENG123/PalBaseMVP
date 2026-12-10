using System;
using UnityEngine;
using PalBaseMVP.Storage;

namespace PalBaseMVP.Core
{
    /// <summary>
    /// 沙盒开局物资。
    ///
    /// 储物容器的内容存在 Dictionary 里，不参与场景序列化，
    /// 所以编辑器里直接 Add 是没用的，必须在运行时灌一次。
    /// 生成器会把容器引用和数量填好，Start 时统一结算。
    /// </summary>
    public class SandboxBootstrap : MonoBehaviour
    {
        [Serializable]
        public struct InitialStock
        {
            public StorageContainerBase container;
            public ResourceType resource;
            public int amount;
        }

        [Tooltip("开局直接塞进容器里的资源，一辈子只结算一次")]
        public InitialStock[] stocks = new InitialStock[0];

        [Tooltip("开局在世界里掉落的资源（走正常搬运流程）")]
        public InitialStock[] groundDrops = new InitialStock[0];

        void Start()
        {
            Seed();
        }

        public void Seed()
        {
            if (stocks != null)
            {
                for (int i = 0; i < stocks.Length; i++)
                {
                    var stock = stocks[i];
                    if (stock.container == null || stock.amount <= 0) continue;
                    stock.container.Add(stock.resource, stock.amount);
                }
            }

            if (groundDrops != null)
            {
                for (int i = 0; i < groundDrops.Length; i++)
                {
                    var drop = groundDrops[i];
                    if (drop.amount <= 0) continue;

                    Vector3 position = drop.container != null
                        ? drop.container.transform.position + Vector3.up * 0.4f
                        : transform.position;

                    WorldItemDrop.Spawn(drop.resource, drop.amount, position);
                }
            }
        }
    }
}
