using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GameSkills.Evidence
{
    /// <summary>
    /// A small indented JSON writer. JsonUtility cannot write null, nested
    /// free-form objects or number-or-null values, which the reports need.
    /// </summary>
    public sealed class JsonWriter
    {
        readonly StringBuilder m_Text = new StringBuilder(2048);
        readonly Stack<bool> m_HasItems = new Stack<bool>();
        bool m_AfterName;

        public override string ToString() => m_Text.ToString();

        public JsonWriter BeginObject() => Open('{');
        public JsonWriter EndObject() => Close('}');
        public JsonWriter BeginArray() => Open('[');
        public JsonWriter EndArray() => Close(']');

        public JsonWriter Name(string name)
        {
            Separator();
            AppendString(name);
            m_Text.Append(": ");
            m_AfterName = true;
            return this;
        }

        public JsonWriter Value(string value)
        {
            Separator();
            if (value == null) m_Text.Append("null");
            else AppendString(value);
            return this;
        }

        public JsonWriter Value(bool value)
        {
            Separator();
            m_Text.Append(value ? "true" : "false");
            return this;
        }

        public JsonWriter Value(long value)
        {
            Separator();
            m_Text.Append(value.ToString(CultureInfo.InvariantCulture));
            return this;
        }

        public JsonWriter Value(double value)
        {
            Separator();
            if (double.IsNaN(value) || double.IsInfinity(value)) m_Text.Append("null");
            else m_Text.Append(value.ToString("0.######", CultureInfo.InvariantCulture));
            return this;
        }

        public JsonWriter Null()
        {
            Separator();
            m_Text.Append("null");
            return this;
        }

        public JsonWriter Field(string name, string value) => Name(name).Value(value);
        public JsonWriter Field(string name, bool value) => Name(name).Value(value);
        public JsonWriter Field(string name, long value) => Name(name).Value(value);
        public JsonWriter Field(string name, double value) => Name(name).Value(value);

        JsonWriter Open(char bracket)
        {
            Separator();
            m_Text.Append(bracket);
            m_HasItems.Push(false);
            return this;
        }

        JsonWriter Close(char bracket)
        {
            if (m_HasItems.Count == 0) throw new InvalidOperationException("unbalanced JSON");
            bool hadItems = m_HasItems.Pop();
            if (hadItems)
            {
                m_Text.Append('\n');
                Indent();
            }
            m_Text.Append(bracket);
            return this;
        }

        void Separator()
        {
            if (m_AfterName)
            {
                m_AfterName = false;
                return;
            }
            if (m_HasItems.Count == 0) return;
            bool hadItems = m_HasItems.Pop();
            m_HasItems.Push(true);
            if (hadItems) m_Text.Append(',');
            m_Text.Append('\n');
            Indent();
        }

        void Indent()
        {
            m_Text.Append(' ', m_HasItems.Count * 2);
        }

        void AppendString(string value)
        {
            m_Text.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': m_Text.Append("\\\""); break;
                    case '\\': m_Text.Append("\\\\"); break;
                    case '\n': m_Text.Append("\\n"); break;
                    case '\r': m_Text.Append("\\r"); break;
                    case '\t': m_Text.Append("\\t"); break;
                    default:
                        if (c < ' ') m_Text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else m_Text.Append(c);
                        break;
                }
            }
            m_Text.Append('"');
        }
    }
}
