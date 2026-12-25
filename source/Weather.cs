// Starlit Observatory - weather from open-meteo.com, a free service that needs no account. Only asks when the Weather section is switched on.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Observatory
{
    public class Place { public string Name; public double Latitude, Longitude; }
    public class Sky { public string Words; public double Now, Feels, Wind; public bool Metric; public string Degrees(double v) { return Math.Round(v).ToString("0") + (Metric ? "°C" : "°F"); } public string Breeze { get { return "Wind " + Math.Round(Wind).ToString("0") + (Metric ? " km/h" : " mph"); } } }

    public static class Weather
    {
        public static string Fetch(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; HttpWebRequest q = (HttpWebRequest)WebRequest.Create(url); q.Timeout = q.ReadWriteTimeout = 10000; q.UserAgent = "StarlitObservatory";
            using (WebResponse a = q.GetResponse()) using (StreamReader r = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return r.ReadToEnd();
        }
        static string Word(string json, string name) { Match m = Regex.Match(json, "\"" + name + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""); if (!m.Success) return ""; try { return Regex.Unescape(m.Groups[1].Value); } catch (ArgumentException) { return m.Groups[1].Value; } }
        static double Number(string json, string name) { Match m = Regex.Match(json, "\"" + name + "\"\\s*:\\s*(-?[0-9.]+(?:[eE][-+]?[0-9]+)?)"); double v; return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }

        // "Greenville, North Carolina": the service searches by the first part, the rest puts the best matches first
        public static List<Place> Find(string typed) { string[] p = typed.Split(new char[] { ',' }, 2); return Places(Fetch("https://geocoding-api.open-meteo.com/v1/search?count=20&format=json&name=" + Uri.EscapeDataString(p[0].Trim())), p.Length > 1 ? p[1] : ""); }
        public static List<Place> Places(string json, string rest)
        {
            List<Place> o = new List<Place>(); rest = rest.Trim(); foreach (Match m in Regex.Matches(json, "\\{[^{}]*\"latitude\"[^{}]*\\}"))
            {
                string j = m.Value; double a = Number(j, "latitude"), b = Number(j, "longitude"); if (double.IsNaN(a) || double.IsNaN(b)) continue;
                Place p = new Place { Latitude = a, Longitude = b, Name = string.Join(", ", new string[] { Word(j, "name"), Word(j, "admin1"), Word(j, "country") }.Where(s => s.Length > 0).Distinct().ToArray()) }; if (!o.Any(x => x.Name == p.Name)) o.Add(p);
            }
            return o.OrderBy(p => rest.Length > 0 && p.Name.Split(',').Skip(1).Any(s => s.Trim().StartsWith(rest, StringComparison.CurrentCultureIgnoreCase) || Initials(s) == rest.ToUpperInvariant()) ? 0 : 1).Take(6).ToList();
        }
        static string Initials(string s) { return new string(s.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0])).ToArray()); }

        public static Sky At(Place p, bool metric)
        {
            return Read(Fetch("https://api.open-meteo.com/v1/forecast?latitude=" + p.Latitude.ToString("0.###", CultureInfo.InvariantCulture) + "&longitude=" + p.Longitude.ToString("0.###", CultureInfo.InvariantCulture) + "&current=temperature_2m,apparent_temperature,weather_code,wind_speed_10m" + (metric ? "" : "&temperature_unit=fahrenheit&wind_speed_unit=mph")), metric);
        }
        public static Sky Read(string json, bool metric)
        {
            int i = json.IndexOf("\"current\""); if (i < 0) throw new InvalidDataException("no weather in the answer"); json = json.Substring(i); Sky s = new Sky { Metric = metric, Now = Number(json, "temperature_2m"), Feels = Number(json, "apparent_temperature"), Wind = Number(json, "wind_speed_10m"), Words = Say(Number(json, "weather_code")) };
            if (double.IsNaN(s.Now)) throw new InvalidDataException("no temperature in the answer"); return s;
        }
        static string Say(double code)
        {
            if (double.IsNaN(code)) return "Now"; int c = (int)code; return c == 0 ? "Clear" : c == 1 ? "Mostly clear" : c == 2 ? "Partly cloudy" : c == 3 ? "Overcast" : c == 45 || c == 48 ? "Fog" : c >= 51 && c <= 55 ? "Drizzle" : c == 56 || c == 57 ? "Freezing drizzle" : c >= 61 && c <= 65 ? "Rain" : c == 66 || c == 67 ? "Freezing rain" : c >= 71 && c <= 77 ? "Snow" : c >= 80 && c <= 82 ? "Showers" : c == 85 || c == 86 ? "Snow showers" : c == 95 ? "Thunderstorm" : c == 96 || c == 99 ? "Thunderstorm with hail" : "Now";
        }
    }
}
