using System;

namespace WpfClient.Models
{
    public class MaterialStock
    {
        public string ItemName { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Article { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public double FinalBalance { get; set; }
    }
}
