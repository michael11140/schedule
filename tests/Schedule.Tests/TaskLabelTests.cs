using Schedule.Web.Controllers;
using Schedule.Web.Data.Entities;

namespace Schedule.Tests;

/// <summary>工作色塊上的字：產線・機台・工作項目，有填的才寫。用虛構的項目、產線、機台。</summary>
public class TaskLabelTests
{
    private static WorkTask Task(bool line, bool equip) => new()
    {
        ItemCode = "ITEM", Item = new TaskItem { Code = "ITEM", Name = "保養" },
        LineCode = line ? "L1" : null, Line = line ? new Line { Code = "L1", Name = "一線" } : null,
        EquipmentCode = equip ? "M1" : null, Equipment = equip ? new Equipment { Code = "M1", Name = "一號機", LineCode = "L1" } : null,
    };

    [Fact] public void ItemOnly() => Assert.Equal("保養", TasksController.Label(Task(false, false)));
    [Fact] public void ItemAndLine() => Assert.Equal("一線・保養", TasksController.Label(Task(true, false)));
    [Fact] public void ItemLineAndEquipment() => Assert.Equal("一線・一號機・保養", TasksController.Label(Task(true, true)));
}
