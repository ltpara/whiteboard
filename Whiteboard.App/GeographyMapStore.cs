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
    internal sealed class MapCoordinate
    {
        [DataMember(Order = 0)] public double Longitude { get; set; }
        [DataMember(Order = 1)] public double Latitude { get; set; }
    }

    [DataContract]
    internal sealed class MapPolygon
    {
        [DataMember(Order = 0)] public List<MapCoordinate> Points { get; set; }
    }

    [DataContract]
    internal sealed class MapCountry
    {
        [DataMember(Order = 0)] public string ChineseName { get; set; }
        [DataMember(Order = 1)] public string EnglishName { get; set; }
        [DataMember(Order = 2)] public string Code { get; set; }
        [DataMember(Order = 3)] public string Continent { get; set; }
        [DataMember(Order = 4)] public string Subregion { get; set; }
        [DataMember(Order = 5)] public List<MapPolygon> Polygons { get; set; }
    }

    internal static class GeographyMapStore
    {
        private const string ResourceName = "Whiteboard.App.Data.GeographySources.zip";
        private static readonly Lazy<List<MapCountry>> Countries = new Lazy<List<MapCountry>>(Load, true);

        public static IReadOnlyList<MapCountry> All => Countries.Value;

        public static MapCountry Find(string code) => Countries.Value.FirstOrDefault(country =>
            string.Equals(country.Code, code, StringComparison.OrdinalIgnoreCase));

        public static IReadOnlyList<MapCountry> Search(string query, int maximumResults = 40)
        {
            string value = (query ?? string.Empty).Trim();
            if (value.Length == 0 || maximumResults < 1) return Countries.Value.Take(maximumResults).ToArray();
            return Countries.Value.Where(country => country.ChineseName.IndexOf(value,
                    StringComparison.OrdinalIgnoreCase) >= 0 || country.EnglishName.IndexOf(value,
                    StringComparison.OrdinalIgnoreCase) >= 0 || country.Code.StartsWith(value,
                    StringComparison.OrdinalIgnoreCase))
                .Take(maximumResults).ToArray();
        }

        private static List<MapCountry> Load()
        {
            using (Stream resource = typeof(GeographyMapStore).Assembly.GetManifestResourceStream(ResourceName))
            {
                if (resource == null) throw new InvalidOperationException("离线地图数据资源缺失。");
                using (var archive = new ZipArchive(resource, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry data = archive.GetEntry("countries.json");
                    if (data == null) throw new InvalidOperationException("离线国家与地区数据文件缺失。");
                    using (Stream stream = data.Open())
                    {
                        var serializer = new DataContractJsonSerializer(typeof(List<MapCountry>),
                            new DataContractJsonSerializerSettings { MaxItemsInObjectGraph = 50000 });
                        var countries = (List<MapCountry>)serializer.ReadObject(stream);
                        if (countries == null || countries.Count < 150 || countries.Any(country =>
                            country == null || string.IsNullOrWhiteSpace(country.ChineseName) ||
                            string.IsNullOrWhiteSpace(country.EnglishName) || string.IsNullOrWhiteSpace(country.Code) ||
                            country.Polygons == null || country.Polygons.Count == 0 || country.Polygons.Any(polygon =>
                                polygon?.Points == null || polygon.Points.Count < 4 ||
                                polygon.Points.Any(point => point == null || double.IsNaN(point.Longitude) ||
                                    double.IsInfinity(point.Longitude) || point.Longitude < -180 || point.Longitude > 180 ||
                                    double.IsNaN(point.Latitude) || double.IsInfinity(point.Latitude) ||
                                    point.Latitude < -90 || point.Latitude > 90))) ||
                            countries.Select(country => country.Code).Distinct(StringComparer.Ordinal).Count() != countries.Count)
                            throw new SerializationException("离线地图数据不完整或无效。");
                        return countries.OrderBy(country => country.ChineseName, StringComparer.CurrentCulture).ToList();
                    }
                }
            }
        }
    }
}
