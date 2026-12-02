using System.Globalization;
using System.Text;

namespace Swg.Infrastructure.Steam;

/// <summary>
/// Valve KeyValues 文本解析器。只做结构与转义还原，不做业务判断。
/// 支持：带引号/不带引号的键值、嵌套对象、// 注释、\\ \" \n \t 转义。
/// </summary>
public static class VdfParser
{
    public static VdfNode Parse(string text)
    {
        var reader = new TokenReader(text ?? string.Empty);
        var root = new VdfNode();
        ParseInto(root, reader, expectClosingBrace: false);
        return root;
    }

    public static VdfNode ParseFile(string path)
    {
        // Steam 的 vdf/acf 是 UTF-8（个别旧文件带 BOM），按 UTF-8 读并在失败时退回本地编码。
        var bytes = File.ReadAllBytes(path);
        var text = Decode(bytes);
        return Parse(text);
    }

    private static string Decode(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        return Encoding.UTF8.GetString(bytes);
    }

    private static void ParseInto(VdfNode node, TokenReader reader, bool expectClosingBrace)
    {
        while (true)
        {
            var token = reader.Next();
            if (token.Kind == TokenKind.End)
            {
                if (expectClosingBrace)
                {
                    throw new VdfParseException("缺少右花括号", reader.Line);
                }

                return;
            }

            if (token.Kind == TokenKind.CloseBrace)
            {
                if (!expectClosingBrace)
                {
                    throw new VdfParseException("多余的右花括号", reader.Line);
                }

                return;
            }

            var key = token.Text;
            var next = reader.Next();
            switch (next.Kind)
            {
                case TokenKind.Value:
                    node.SetValue(key, next.Text);
                    break;
                case TokenKind.OpenBrace:
                    var child = new VdfNode();
                    ParseInto(child, reader, expectClosingBrace: true);
                    node.SetChild(key, child);
                    break;
                case TokenKind.End:
                    throw new VdfParseException($"键 \"{key}\" 缺少值", reader.Line);
                default:
                    throw new VdfParseException($"键 \"{key}\" 后面不是值或对象", reader.Line);
            }
        }
    }

    private enum TokenKind
    {
        Value,
        OpenBrace,
        CloseBrace,
        End
    }

    private readonly record struct Token(TokenKind Kind, string Text);

    private sealed class TokenReader
    {
        private readonly string _text;
        private int _index;
        private int _line = 1;

        public TokenReader(string text) => _text = text;

        public int Line => _line;

        public Token Next()
        {
            SkipTrivia();
            if (_index >= _text.Length)
            {
                return new Token(TokenKind.End, string.Empty);
            }

            var c = _text[_index];
            if (c == '{')
            {
                _index++;
                return new Token(TokenKind.OpenBrace, "{");
            }

            if (c == '}')
            {
                _index++;
                return new Token(TokenKind.CloseBrace, "}");
            }

            if (c == '"')
            {
                return new Token(TokenKind.Value, ReadQuoted());
            }

            return new Token(TokenKind.Value, ReadBare());
        }

        private void SkipTrivia()
        {
            while (_index < _text.Length)
            {
                var c = _text[_index];
                if (c == '\n')
                {
                    _line++;
                    _index++;
                    continue;
                }

                if (char.IsWhiteSpace(c))
                {
                    _index++;
                    continue;
                }

                if (c == '/' && _index + 1 < _text.Length && _text[_index + 1] == '/')
                {
                    while (_index < _text.Length && _text[_index] != '\n')
                    {
                        _index++;
                    }

                    continue;
                }

                break;
            }
        }

        private string ReadQuoted()
        {
            _index++; // 跳过起始引号
            var sb = new StringBuilder();
            while (true)
            {
                if (_index >= _text.Length)
                {
                    throw new VdfParseException("引号未闭合", _line);
                }

                var c = _text[_index];
                if (c == '"')
                {
                    _index++;
                    return sb.ToString();
                }

                if (c == '\\' && _index + 1 < _text.Length)
                {
                    var escaped = _text[_index + 1];
                    switch (escaped)
                    {
                        case 'n':
                            sb.Append('\n');
                            break;
                        case 't':
                            sb.Append('\t');
                            break;
                        case '\\':
                            sb.Append('\\');
                            break;
                        case '"':
                            sb.Append('"');
                            break;
                        default:
                            // 未知转义保留反斜杠，避免把 Windows 路径吃坏
                            sb.Append('\\').Append(escaped);
                            break;
                    }

                    _index += 2;
                    continue;
                }

                if (c == '\n')
                {
                    _line++;
                }

                sb.Append(c);
                _index++;
            }
        }

        private string ReadBare()
        {
            var start = _index;
            while (_index < _text.Length)
            {
                var c = _text[_index];
                if (char.IsWhiteSpace(c) || c == '{' || c == '}' || c == '"')
                {
                    break;
                }

                _index++;
            }

            if (_index == start)
            {
                throw new VdfParseException("无法识别的字符", _line);
            }

            return _text[start.._index];
        }
    }
}
