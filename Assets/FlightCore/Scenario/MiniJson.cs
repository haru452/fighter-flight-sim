using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FlightCore.Scenarios
{
    /// <summary>
    /// Minimal JSON reader. FlightCore must compile in Unity (no System.Text.Json), and JsonUtility cannot express
    /// optional fields and would make headless and Unity read scenarios differently, so the scenario format is read
    /// by this small parser: objects (Dictionary), arrays (List), numbers (double, InvariantCulture), strings,
    /// true/false/null. Errors throw FormatException; this is parse-time only, never used inside the physics.
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string text)
        {
            if (text == null) throw new FormatException("JSON text is null");
            var p = new Reader(text);
            p.SkipWs();
            object v = p.Value();
            p.SkipWs();
            if (!p.End) throw p.Error("unexpected trailing characters");
            return v;
        }

        private sealed class Reader
        {
            private readonly string _s;
            private int _i;
            public Reader(string s) { _s = s; }
            public bool End { get { return _i >= _s.Length; } }

            public FormatException Error(string msg)
            {
                return new FormatException("JSON error at position " + _i + ": " + msg);
            }

            public void SkipWs()
            {
                while (_i < _s.Length && (_s[_i] == ' ' || _s[_i] == '\t' || _s[_i] == '\r' || _s[_i] == '\n')) _i++;
            }

            public object Value()
            {
                if (End) throw Error("unexpected end of input");
                char c = _s[_i];
                if (c == '{') return Obj();
                if (c == '[') return Arr();
                if (c == '"') return Str();
                if (c == '-' || (c >= '0' && c <= '9')) return Num();
                if (Literal("true")) return true;
                if (Literal("false")) return false;
                if (Literal("null")) return null;
                throw Error("unexpected character '" + c + "'");
            }

            private bool Literal(string word)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) return false;
                _i += word.Length;
                return true;
            }

            private void Expect(char c)
            {
                if (End || _s[_i] != c) throw Error("expected '" + c + "'");
                _i++;
            }

            private Dictionary<string, object> Obj()
            {
                var d = new Dictionary<string, object>();
                Expect('{');
                SkipWs();
                if (!End && _s[_i] == '}') { _i++; return d; }
                while (true)
                {
                    SkipWs();
                    if (End || _s[_i] != '"') throw Error("expected string key");
                    string key = Str();
                    SkipWs();
                    Expect(':');
                    SkipWs();
                    d[key] = Value();
                    SkipWs();
                    if (!End && _s[_i] == ',') { _i++; continue; }
                    Expect('}');
                    return d;
                }
            }

            private List<object> Arr()
            {
                var l = new List<object>();
                Expect('[');
                SkipWs();
                if (!End && _s[_i] == ']') { _i++; return l; }
                while (true)
                {
                    SkipWs();
                    l.Add(Value());
                    SkipWs();
                    if (!End && _s[_i] == ',') { _i++; continue; }
                    Expect(']');
                    return l;
                }
            }

            private string Str()
            {
                Expect('"');
                var sb = new StringBuilder();
                while (true)
                {
                    if (End) throw Error("unterminated string");
                    char c = _s[_i++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (End) throw Error("unterminated escape");
                    char e = _s[_i++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            int code;
                            if (_i + 4 > _s.Length || !int.TryParse(_s.Substring(_i, 4), NumberStyles.AllowHexSpecifier,
                                CultureInfo.InvariantCulture, out code)) throw Error("bad \\u escape");
                            sb.Append((char)code);
                            _i += 4;
                            break;
                        default: throw Error("bad escape '\\" + e + "'");
                    }
                }
            }

            private double Num()
            {
                int start = _i;
                while (_i < _s.Length && "+-0123456789.eE".IndexOf(_s[_i]) >= 0) _i++;
                double v;
                if (!double.TryParse(_s.Substring(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                    throw Error("bad number");
                return v;
            }
        }
    }
}
