using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class RhmiDescriptionTests
{
    private const string TwoStates = """
        <pluginApps>
          <pluginApp>
            <hmiStates>
              <hmiState id="1" textModel="10">
                <components>
                  <list id="3" model="20"/>
                </components>
              </hmiState>
              <hmiState id="2" textModel="11">
                <components>
                  <button id="4" model="12"/>
                </components>
              </hmiState>
            </hmiStates>
          </pluginApp>
        </pluginApps>
        """;

    [Fact]
    public void Visible_state_wins_over_the_longer_hidden_list()
    {
        RhmiDescription.TryParse(TwoStates, out var apps).Should().BeTrue();
        var book = new RhmiLayoutBook();
        book.Remember(7, apps);
        book.NoteModel(7, 10, "Liste", null);
        book.NoteModel(7, 20, null, ["Alpha", "Beta"]);
        book.NoteModel(7, 11, "Hinweis", null);
        book.NoteModel(7, 12, "Schließen", null);
        book.NoteProperty(7, 1, RhmiDescription.PropertyVisible, false);
        book.NoteProperty(7, 2, RhmiDescription.PropertyVisible, true);

        var menu = book.Render(_ => "androidautoidrive.com.audible.application")
            .Should().ContainSingle().Subject;
        menu.Title.Should().Be("Hinweis");
        menu.Rows.Select(row => row.Label).Should().Equal("Schließen");
        menu.Rows[0].Selectable.Should().BeTrue();
    }

    [Fact]
    public void SetData_with_several_strings_is_a_list_for_any_model()
    {
        var msg = EtchCodec.EncodeTopStruct(
            EtchHashes.RhmiSetData,
            [
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(40)),
                (EtchHashes.ModelId, EtchCodec.EncodeIntValue(20)),
                (EtchHashes.Value, EtchCodec.EncodeString("Weiterhören")),
                (EtchSdbm.Hash("column"), EtchCodec.EncodeString("Meine Bibliothek")),
            ]);
        var call = RhmiSetDataDecoder.TryDecode(msg);
        call.Should().NotBeNull();
        call!.TableRows.Should().Equal("Weiterhören", "Meine Bibliothek");
    }
}
