namespace PalBaseMVP.Core
{
    /// <summary>帕鲁的工作适应性（对应《幻兽帕鲁》的打工技能）。</summary>
    public enum WorkType
    {
        None = 0,
        Lumber = 1,      // 伐木
        Mining = 2,      // 采矿
        Handiwork = 3,   // 手工作业 / 建造
        Hauling = 4,     // 搬运
        Planting = 5,    // 播种
        Watering = 6,    // 浇水
        Kindling = 7     // 生火
    }

    /// <summary>MVP 阶段的四种基础资源。</summary>
    public enum ResourceType
    {
        Wood = 0,
        Stone = 1,
        Berry = 2,
        Fiber = 3
    }

    /// <summary>帕鲁 AI 的五个核心状态（Carried 为抱起交互的附加状态）。</summary>
    public enum PalState
    {
        Idle = 0,
        MoveToJob = 1,
        Working = 2,
        NeedCare = 3,
        Sleeping = 4,
        Carried = 5
    }

    /// <summary>任务工单类型。</summary>
    public enum JobType
    {
        Build = 0,
        Production = 1,
        Haul = 2,
        Manual = 3
    }

    /// <summary>
    /// 任务优先级：数值越大越优先。
    /// 手动指派 &gt; 建造 &gt; 生产/采集 &gt; 搬运。
    /// </summary>
    public enum JobPriority
    {
        Haul = 0,
        Production = 10,
        Build = 20,
        Manual = 30
    }

    /// <summary>建筑运行时状态。</summary>
    public enum BuildingState
    {
        Blueprint = 0,
        Active = 1
    }

    /// <summary>建筑分类（对应建造菜单分组）。</summary>
    public enum BuildingCategory
    {
        Core = 0,
        Production = 1,
        Logistics = 2,
        Agriculture = 3,
        Utility = 4
    }

    /// <summary>帕鲁的照料任务类型。</summary>
    public enum CareTask
    {
        None = 0,
        Eat = 1,
        Rest = 2,
        Sleep = 3
    }

    /// <summary>枚举到中文显示名的映射，UI 与日志统一走这里。</summary>
    public static class EnumDisplay
    {
        public static string ToChinese(this WorkType type)
        {
            switch (type)
            {
                case WorkType.Lumber: return "伐木";
                case WorkType.Mining: return "采矿";
                case WorkType.Handiwork: return "手工作业";
                case WorkType.Hauling: return "搬运";
                case WorkType.Planting: return "播种";
                case WorkType.Watering: return "浇水";
                case WorkType.Kindling: return "生火";
                default: return "无";
            }
        }

        public static string ToChinese(this ResourceType type)
        {
            switch (type)
            {
                case ResourceType.Wood: return "木材";
                case ResourceType.Stone: return "石头";
                case ResourceType.Berry: return "浆果";
                case ResourceType.Fiber: return "纤维";
                default: return type.ToString();
            }
        }

        public static string ToChinese(this PalState state)
        {
            switch (state)
            {
                case PalState.Idle: return "空闲";
                case PalState.MoveToJob: return "前往工作";
                case PalState.Working: return "工作中";
                case PalState.NeedCare: return "需要照料";
                case PalState.Sleeping: return "睡觉中";
                case PalState.Carried: return "被抱起";
                default: return state.ToString();
            }
        }
    }
}
