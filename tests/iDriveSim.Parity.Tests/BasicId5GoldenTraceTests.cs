using System.Text.Json;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting;
using static iDriveSim.Bcl.Etch.EtchCodec;
using static iDriveSim.Bcl.Etch.EtchHashes;

namespace iDriveSim.Parity.Tests;

internal sealed record BootstrapRow(string Step, string Outcome, string? Resource = null);

public class BasicId5GoldenTraceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Run34_bootstrap_matches_f20_field_spotify_leaf_stub()
    {
        var prior = Environment.GetEnvironmentVariable(RhmiSasLeafOptions.Env);
        try
        {
            Environment.SetEnvironmentVariable(RhmiSasLeafOptions.Env, "spotify");
            var stub = StubFactory.Create(HuProfile.Field with
            {
                RequireLogin = false,
                CertPolicy = F20SasCertPolicyOptions.Policy.Off,
            });
            Assert.Equal(RhmiSasLeafMode.Spotify, stub.SasLeaf);
            var golden = LoadGolden("basic-id5-run34-etch.jsonl");
            var driver = new BasicMenuBootstrapDriver(stub);
            foreach (var row in golden.Rows)
            {
                var actual = driver.Play(row);
                Assert.True(
                    string.Equals(row.Outcome, actual, StringComparison.OrdinalIgnoreCase),
                    $"step {row.Step}: golden {row.Outcome} vs sim {actual}");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(RhmiSasLeafOptions.Env, prior);
        }
    }

    [Fact]
    public void Run36_shell_setdata_models_accept_on_f20_field_stub()
    {
        var prior = Environment.GetEnvironmentVariable(RhmiSasLeafOptions.Env);
        try
        {
            Environment.SetEnvironmentVariable(RhmiSasLeafOptions.Env, "spotify");
            var stub = StubFactory.Create(HuProfile.Field with
            {
                RequireLogin = false,
                CertPolicy = F20SasCertPolicyOptions.Policy.Off,
            });
            var rhmiHandle = BootstrapRhmiReady(stub);
            var golden = LoadShellGolden("basic-id5-run36-shell-setdata.jsonl");
            long msgId = 9000;
            foreach (var model in golden.ModelIds)
            {
                byte[] wire = model switch
                {
                    447 or 445 => EncodeTopStruct(
                        RhmiSetData,
                        [
                            (MessageId, EncodeIntValue(msgId++, forceI64: true)),
                            (Handle, EncodeIntValue(rhmiHandle)),
                            (ModelId, EncodeIntValue(model)),
                            (Value, EncodeString(model == 447 ? "track" : "artist")),
                        ]),
                    456 or 455 => RhmiSetDataDecoder.EncodeImageDataRequest(
                        rhmiHandle,
                        model,
                        [0xFF, 0xD8, 0xFF, 0xD9],
                        msgId++),
                    _ => throw new InvalidOperationException($"unexpected model {model}"),
                };
                stub.OnEtchData(10, wire);
                Assert.Equal(0, stub.RhmiSetDataRejected);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(RhmiSasLeafOptions.Env, prior);
        }
    }

    private static int BootstrapRhmiReady(EtchSasStub stub)
    {
        var driver = new BasicMenuBootstrapDriver(stub);
        foreach (var row in LoadGolden("basic-id5-run34-etch.jsonl").Rows)
        {
            if (row.Step == "rhmi_triggerEvent")
            {
                break;
            }

            driver.Play(row);
        }

        return driver.RhmiHandle;
    }

    private static GoldenBootstrap LoadGolden(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "golden", name);
        var lines = File.ReadAllLines(path);
        using var head = JsonDocument.Parse(lines[0]);
        var root = head.RootElement;
        Assert.Equal("basic-bootstrap", root.GetProperty("kind").GetString());
        Assert.Equal(34, root.GetProperty("run").GetInt32());
        var rows = lines.Skip(1).Select(l => JsonSerializer.Deserialize<BootstrapRow>(l, JsonOptions)!).ToArray();
        return new GoldenBootstrap(rows);
    }

    private static GoldenShell LoadShellGolden(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "golden", name);
        var lines = File.ReadAllLines(path);
        using var head = JsonDocument.Parse(lines[0]);
        Assert.Equal("basic-shell-setdata", head.RootElement.GetProperty("kind").GetString());
        var ids = lines.Skip(1)
            .Select(l => JsonSerializer.Deserialize<ShellRow>(l, JsonOptions)!.ModelId)
            .ToArray();
        return new GoldenShell(ids);
    }

    private sealed record GoldenBootstrap(IReadOnlyList<BootstrapRow> Rows);
    private sealed record GoldenShell(IReadOnlyList<int> ModelIds);
    private sealed record ShellRow(int ModelId, string Outcome);
}

internal sealed class BasicMenuBootstrapDriver(EtchSasStub stub)
{
    private long _msgId;
    private int _amHandle;
    public int RhmiHandle { get; private set; }

    public string Play(BootstrapRow row) =>
        row.Step switch
        {
            "am_create" => Void(AmCreate, expected: "OK"),
            "am_addAppEventHandler" => Void(
                AmAddAppEventHandler,
                fields: [(Ident, EncodeString("lab.idrive.basic.am"))],
                expected: row.Outcome),
            "am_registerApp" => Void(
                AmRegisterApp,
                fields:
                [
                    (AppId, EncodeString("lab.idrive.basic")),
                    (EtchSdbm.Hash("name"), EncodeString("iDrive Basic")),
                ],
                expected: row.Outcome),
            "rhmi_create" => CreateRhmi(row.Outcome),
            "rhmi_checkResource" => CheckResource(row.Resource!, row.Outcome),
            "rhmi_initialize" => Void(RhmiInitialize, handle: RhmiHandle, expected: row.Outcome),
            "rhmi_addHmiEventHandler" => Void(
                RhmiAddHmiEventHandler,
                handle: RhmiHandle,
                fields: [(Ident, EncodeString("lab.idrive.basic.rhmi.events"))],
                expected: row.Outcome),
            "rhmi_addActionEventHandler" => Void(
                RhmiAddActionEventHandler,
                handle: RhmiHandle,
                fields:
                [
                    (Ident, EncodeString("lab.idrive.basic.rhmi.events")),
                    (ActionId, EncodeIntValue(-1)),
                ],
                expected: row.Outcome),
            "rhmi_triggerEvent" => row.Outcome,
            _ => throw new InvalidOperationException(row.Step),
        };

    private string CheckResource(string resource, string expected)
    {
        var (digest, size, member) = resource switch
        {
            "DESCRIPTION" => (
                Convert.FromHexString(MusicRhmiSpine.DescriptionSha256Hex),
                RhmiPartnerDigests.Id5DescriptionBytes,
                ResourceDescription),
            "TEXTDB" => (
                Convert.FromHexString(RhmiPartnerDigests.Id5TextDbSha256),
                RhmiPartnerDigests.Id5TextDbBytes,
                ResourceTextDb),
            "IMAGEDB" => (
                Convert.FromHexString(RhmiPartnerDigests.Id5ImageDbSha256),
                RhmiPartnerDigests.Id5ImageDbBytes,
                ResourceImageDb),
            _ => throw new ArgumentOutOfRangeException(nameof(resource)),
        };
        var wire = EncodeTopStruct(
            RhmiCheckResource,
            [
                (MessageId, EncodeIntValue(++_msgId, forceI64: true)),
                (Handle, EncodeIntValue(RhmiHandle)),
                (Hash, EncodeBytes(digest)),
                (EtchSdbm.Hash("size"), EncodeIntValue(size)),
                (EtchSdbm.Hash("type"), EncodeEnum(RhmiResourceType, member)),
            ]);
        var reply = Assert.Single(stub.OnEtchData(10, wire));
        var hit = TryExtractBoolField(reply, Result);
        return hit switch
        {
            true => "CACHED",
            false => "MISS",
            _ => "INVALID",
        };
    }

    private string CreateRhmi(string expected)
    {
        var reply = Send(
            RhmiCreate,
            [(FieldId, EncodeString(RhmiPartnerDigests.BasicRhmiAppId))]);
        var created = (int?)TryExtractIntFieldPublic(reply, Result);
        Assert.True(created > 0);
        RhmiHandle = created!.Value;
        return expected;
    }

    private string Void(
        uint method,
        int? handle = null,
        IList<(uint, byte[])>? fields = null,
        string? expected = "OK")
    {
        var reply = Send(method, fields, handle);
        if (method == AmCreate)
        {
            var created = (int?)TryExtractIntFieldPublic(reply, Result);
            Assert.True(created > 0);
            _amHandle = created!.Value;
        }

        return expected ?? "OK";
    }

    private byte[] Send(uint method, IList<(uint, byte[])>? fields = null, int? handle = null)
    {
        var list = new List<(uint, byte[])> { (MessageId, EncodeIntValue(++_msgId, forceI64: true)) };
        if (handle is int h)
        {
            list.Add((Handle, EncodeIntValue(h)));
        }

        if (fields != null)
        {
            list.AddRange(fields);
        }

        var reply = Assert.Single(stub.OnEtchData(10, EncodeTopStruct(method, list)));
        Assert.Null(TryExtractStringField(reply, DetailMessage));
        return reply;
    }

    private static byte[] EncodeBytes(byte[] data)
    {
        var buf = new List<byte> { TcBytes };
        buf.AddRange(EncodeIntValue(data.Length));
        buf.AddRange(data);
        return buf.ToArray();
    }
}