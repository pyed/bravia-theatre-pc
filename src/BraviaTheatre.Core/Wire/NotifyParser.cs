using System.Collections.Generic;

namespace BraviaTheatre.Core.Wire;

public static class NotifyParser
{
    /// <summary>
    /// Every state change in a notification, in order. The format holds a list, as an answer to a
    /// state query does; reading only its first entry left the others to the next keepalive.
    /// </summary>
    public static IReadOnlyList<(string Path, object? Value)> ParseNotifyEntries(byte[] raw)
    {
        var fields = DecodeFields(raw);

        if (fields.TryGetValue(3, out var f3) && f3.BytesValue != null && f3.BytesValue.Length > 256)
            return [("system_setting.application_list", null)];

        return fields.TryGetValue(2, out var f2) && f2.BytesValue != null
            ? DecodeEntries(f2.BytesValue)
            : [];
    }

    public static (string? path, object? value) ParseNotifyMessage(byte[] raw) => First(ParseNotifyEntries(raw));

    public static (string? path, object? value) DecodeNotifyDelta(byte[] payload) => First(DecodeEntries(payload));

    private static (string? path, object? value) First(IReadOnlyList<(string Path, object? Value)> entries) =>
        entries.Count > 0 ? entries[0] : (null, null);

    private static List<(string Path, object? Value)> DecodeEntries(byte[] payload)
    {
        var entries = new List<(string Path, object? Value)>();
        foreach (var states in DecodeListItems(payload))
        {
            foreach (var entry in DecodeListItems(states))
            {
                var fields = DecodeFields(entry);
                if (!fields.TryGetValue(1, out var f1)
                    || f1.BytesValue == null
                    || StateValueCodec.DecodeUtf8(f1.BytesValue) is not { Length: > 0 } path)
                {
                    continue;
                }

                var value = StateValueCodec.Decode(fields);

                // Some firmware uses the short wire path and reports its value as an int.
                if (path == "sound_field")
                {
                    path = "sound_setting.sound_field";
                    if (value is int number) value = number != 0;
                }

                entries.Add((path, value));
            }
        }

        return entries;
    }

    /// <summary>The messages in a repeated field 1.</summary>
    private static IEnumerable<byte[]> DecodeListItems(byte[] message)
    {
        var pos = 0;
        while (pos < message.Length
            && ProtobufWireCodec.TryDecodeField(message, pos, out var field, out var nextPos)
            && field != null)
        {
            if (field.FieldNumber == 1 && field.WireType == 2 && field.BytesValue != null)
                yield return field.BytesValue;
            pos = nextPos;
        }
    }

    private static Dictionary<int, DecodedField> DecodeFields(byte[] message)
    {
        var fields = new Dictionary<int, DecodedField>();
        var pos = 0;
        while (pos < message.Length
            && ProtobufWireCodec.TryDecodeField(message, pos, out var field, out var nextPos)
            && field != null)
        {
            fields[field.FieldNumber] = field;
            pos = nextPos;
        }

        return fields;
    }
}
