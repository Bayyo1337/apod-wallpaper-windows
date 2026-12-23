using System.Buffers;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace APODWallpaper;

internal static class TextFormatting
{
   private const int StackCharThreshold = 512;

   internal static string? StripHtml(string? html)
   {
      if (string.IsNullOrWhiteSpace(html))
      {
         return null;
      }

      var source = html.AsSpan();
      char[]? rented = null;
      var buffer = source.Length <= StackCharThreshold
         ? stackalloc char[StackCharThreshold]
         : (rented = ArrayPool<char>.Shared.Rent(source.Length));

      try
      {
         var written = 0;
         var index = 0;

         while (index < source.Length)
         {
            var nextTag = source[index..].IndexOf('<');

            if (nextTag < 0)
            {
               source[index..].CopyTo(buffer[written..]);
               written += source.Length - index;
               break;
            }

            if (nextTag > 0)
            {
               source.Slice(index, nextTag).CopyTo(buffer[written..]);
               written += nextTag;
               index += nextTag;
            }

            var tagClose = source[(index + 1)..].IndexOf('>');

            if (tagClose < 0)
            {
               buffer[written++] = '<';
               index++;
               continue;
            }

            var tagBody = source.Slice(index + 1, tagClose);

            if (IsLineBreakTag(tagBody))
            {
               buffer[written++] = '\n';
            }

            index += tagClose + 2;
         }

         var trimmed = buffer[..written].Trim();

         if (trimmed.IsEmpty)
         {
            return null;
         }

         var text = trimmed.ToString();

         if (trimmed.IndexOf('&') >= 0)
         {
            text = WebUtility.HtmlDecode(text).Trim();
         }

         return text.Length == 0 ? null : text;
      }
      finally
      {
         if (rented is not null)
         {
            ArrayPool<char>.Shared.Return(rented);
         }
      }
   }

   internal static string FormatReleaseNotes(string? notes, string emptyFallback)
   {
      if (string.IsNullOrWhiteSpace(notes))
      {
         return emptyFallback;
      }

      var remaining = notes.AsSpan();
      var builder = new StringBuilder(notes.Length);
      var firstLine = true;

      while (true)
      {
         var lineBreak = remaining.IndexOf('\n');
         var line = lineBreak >= 0 ? remaining[..lineBreak] : remaining;

         if (line.EndsWith('\r'))
         {
            line = line[..^1];
         }

         if (!firstLine)
         {
            builder.Append(Environment.NewLine);
         }

         firstLine = false;
         AppendFormattedMarkdownLine(builder, line);

         if (lineBreak < 0)
         {
            break;
         }

         remaining = remaining[(lineBreak + 1)..];
      }

      return builder.ToString();
   }

   internal static string ShortenMenuText(string value, int maxTextElements)
   {
      if (value.Length <= maxTextElements)
      {
         return value;
      }

      var text = new StringInfo(value);

      return text.LengthInTextElements <= maxTextElements
         ? value
         : string.Concat(text.SubstringByTextElements(0, maxTextElements - 1), "…");
   }

   internal static bool TryDecodeSha256Hex(ReadOnlySpan<char> hex, Span<byte> destination)
   {
      if (hex.Length != SHA256.HashSizeInBytes * 2 || destination.Length < SHA256.HashSizeInBytes)
      {
         return false;
      }

      var status = Convert.FromHexString(hex, destination, out _, out var bytesWritten);

      return status == OperationStatus.Done && bytesWritten == SHA256.HashSizeInBytes;
   }

   private static bool IsLineBreakTag(ReadOnlySpan<char> tagBody)
   {
      if (tagBody.Length < 2)
      {
         return false;
      }

      if ((tagBody[0] != 'b' && tagBody[0] != 'B') || (tagBody[1] != 'r' && tagBody[1] != 'R'))
      {
         return false;
      }

      var rest = tagBody[2..].Trim();

      return rest.IsEmpty || (rest.Length == 1 && rest[0] == '/');
   }

   private static void AppendFormattedMarkdownLine(StringBuilder builder, ReadOnlySpan<char> line)
   {
      var trimmedStart = line.TrimStart();

      if (TryStripHeadingPrefix(trimmedStart, out var headingText))
      {
         AppendInlineMarkdown(builder, headingText);
         return;
      }

      if (TryStripBulletPrefix(trimmedStart, out var bulletText))
      {
         builder.Append("• ");
         AppendInlineMarkdown(builder, bulletText);
         return;
      }

      AppendInlineMarkdown(builder, line);
   }

   private static bool TryStripHeadingPrefix(ReadOnlySpan<char> span, out ReadOnlySpan<char> content)
   {
      var hashes = 0;

      while (hashes < span.Length && hashes < 6 && span[hashes] == '#')
      {
         hashes++;
      }

      if (hashes == 0 || hashes >= span.Length || !char.IsWhiteSpace(span[hashes]))
      {
         content = default;
         return false;
      }

      content = span[hashes..].TrimStart();
      return true;
   }

   private static bool TryStripBulletPrefix(ReadOnlySpan<char> span, out ReadOnlySpan<char> content)
   {
      if (span.Length < 2 || (span[0] != '-' && span[0] != '*') || !char.IsWhiteSpace(span[1]))
      {
         content = default;
         return false;
      }

      content = span[1..].TrimStart();
      return true;
   }

   private static void AppendInlineMarkdown(StringBuilder builder, ReadOnlySpan<char> span)
   {
      var index = 0;

      while (index < span.Length)
      {
         var current = span[index];

         if (current == '`')
         {
            index++;
            continue;
         }

         if (current == '*' && index + 1 < span.Length && span[index + 1] == '*')
         {
            index += 2;
            continue;
         }

         if (current == '[' && TryParseMarkdownLink(span[index..], out var label, out var consumed))
         {
            AppendInlineMarkdown(builder, label);
            index += consumed;
            continue;
         }

         builder.Append(current);
         index++;
      }
   }

   private static bool TryParseMarkdownLink(ReadOnlySpan<char> span, out ReadOnlySpan<char> label, out int consumed)
   {
      var closeBracket = span[1..].IndexOf(']');

      if (closeBracket <= 0)
      {
         label = default;
         consumed = 0;
         return false;
      }

      var openParenIndex = closeBracket + 2;

      if (openParenIndex >= span.Length || span[openParenIndex] != '(')
      {
         label = default;
         consumed = 0;
         return false;
      }

      var closeParen = span[(openParenIndex + 1)..].IndexOf(')');

      if (closeParen <= 0)
      {
         label = default;
         consumed = 0;
         return false;
      }

      label = span.Slice(1, closeBracket);
      consumed = openParenIndex + closeParen + 2;
      return true;
   }
}
