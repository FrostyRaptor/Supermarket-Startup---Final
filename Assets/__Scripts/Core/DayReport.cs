using System;

namespace Supermarket.Core
{
    /// <summary>
    /// Snapshot of a finished business day, shown in the end-of-day popup.
    /// Orders are displayed as an expense but are not subtracted from profit.
    /// </summary>
    [Serializable]
    public class DayReport
    {
        public int day;
        public float sales;
        public float orders;
        public float payroll;
        public float profit;

        public DayReport() { }

        public DayReport(int day, float sales, float orders, float payroll)
        {
            this.day = day;
            this.sales = sales;
            this.orders = orders;
            this.payroll = payroll;
            profit = sales - payroll;
        }

        public DayReport Clone()
        {
            return new DayReport(day, sales, orders, payroll);
        }
    }
}
