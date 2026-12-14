using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace Whiteboard.App
{
    [DataContract]
    public sealed class PeriodicElement
    {
        [DataMember(Order = 0)] public int AtomicNumber { get; set; }
        [DataMember(Order = 1)] public string Symbol { get; set; }
        [DataMember(Order = 2)] public string Name { get; set; }
        [DataMember(Order = 3)] public string AtomicMass { get; set; }
        [DataMember(Order = 4)] public int Group { get; set; }
        [DataMember(Order = 5)] public int Period { get; set; }
        [DataMember(Order = 6)] public string Category { get; set; }
        [DataMember(Order = 7)] public string Phase { get; set; }
        [DataMember(Order = 8)] public string ElectronConfiguration { get; set; }
    }

    internal static class PeriodicTableStore
    {
        private const string ResourceName = "Whiteboard.App.Data.PeriodicTableSources.zip";
        private static readonly Lazy<List<PeriodicElement>> Elements = new Lazy<List<PeriodicElement>>(LoadElements, true);

        public static IReadOnlyList<PeriodicElement> All => Elements.Value;

        public static PeriodicElement Find(string symbol) => Elements.Value.FirstOrDefault(element =>
            string.Equals(element.Symbol, symbol, StringComparison.OrdinalIgnoreCase));

        private static List<PeriodicElement> LoadElements()
        {
            using (Stream resource = typeof(PeriodicTableStore).Assembly.GetManifestResourceStream(ResourceName))
            {
                if (resource == null) throw new InvalidOperationException("元素周期表离线数据缺失。");
                using (var archive = new ZipArchive(resource, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry data = archive.GetEntry("elements.json");
                    if (data == null) throw new InvalidOperationException("元素周期表数据文件缺失。");
                    using (Stream stream = data.Open())
                    {
                        var serializer = new DataContractJsonSerializer(typeof(List<PeriodicElement>),
                            new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 10000 });
                        var elements = (List<PeriodicElement>)serializer.ReadObject(stream);
                        if (elements == null || elements.Count != 118 || elements.Any(element => element == null) ||
                            elements.Select(element => element.AtomicNumber).Distinct().Count() != 118 ||
                            elements.Select(element => element.Symbol).Distinct(StringComparer.Ordinal).Count() != 118 ||
                            elements.Any(element => element == null || element.AtomicNumber < 1 ||
                                element.AtomicNumber > 118 || string.IsNullOrWhiteSpace(element.Symbol) ||
                                string.IsNullOrWhiteSpace(element.Name) || string.IsNullOrWhiteSpace(element.AtomicMass)))
                            throw new SerializationException("元素周期表离线数据不完整。");
                        return elements.OrderBy(element => element.AtomicNumber).ToList();
                    }
                }
            }
        }
    }
}
