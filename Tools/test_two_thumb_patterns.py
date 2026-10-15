import copy
from pathlib import Path
import tempfile
import unittest

from two_thumb_patterns import (arrange_two_thumbs, read_asset_notes, thumb_conflicts,
                                validate_two_thumbs)


def note(lane, time, chain=0, gesture=0, special=False):
    return dict(lane=lane, time=time, chainId=chain, gesture=gesture, special=special, offset=0)


class TwoThumbTests(unittest.TestCase):
    def test_same_side_chords_move_to_opposite_thumbs_at_the_same_beat(self):
        for lanes in ((0, 1), (3, 4)):
            original = [note(lanes[0], 2), note(lanes[1], 2)]
            arranged, report = arrange_two_thumbs(original)
            self.assertEqual(len(arranged), 2)
            self.assertEqual({n['lane'] < 2 for n in arranged}, {True, False})
            self.assertEqual([n['time'] for n in arranged], [2, 2])
            self.assertEqual(report['removed_note_count'], 0)

    def test_holds_reserve_the_whole_hand_and_keep_all_checkpoints(self):
        original = [note(3, 2, 7), note(3, 4, 7), note(4, 3), note(4, 4), note(4, 4.1)]
        arranged, _ = arrange_two_thumbs(original)
        self.assertEqual([n for n in arranged if n['chainId']], original[:2])
        self.assertTrue(all(n['lane'] < 2 for n in arranged if not n['chainId']))
        validate_two_thumbs(arranged)

    def test_near_simultaneous_attacks_and_flicks_need_thumb_recovery_time(self):
        original = [note(3, 2, gesture=3), note(4, 2.1), note(1, 2.4)]
        arranged, _ = arrange_two_thumbs(original)
        self.assertIn(original[0], arranged)
        self.assertTrue(next(n for n in arranged if n['time'] == 2.1)['lane'] < 2)
        validate_two_thumbs(arranged)

    def test_when_both_hands_are_held_no_third_input_is_added(self):
        original = [note(0, 2, 1), note(0, 4, 1), note(3, 2, 2), note(3, 4, 2), note(4, 3)]
        arranged, report = arrange_two_thumbs(original)
        self.assertEqual(arranged, sorted(original[:4], key=lambda n: (n['time'], n['lane'])))
        self.assertEqual(report['removed_note_count'], 1)

    def test_special_paths_source_data_and_repeated_arrangement_are_preserved(self):
        original = [note(3, 2), note(4, 2), note(2, 4, 8, special=True), note(2, 5, 8, special=True)]
        snapshot = copy.deepcopy(original)
        arranged, _ = arrange_two_thumbs(original)
        self.assertEqual(original, snapshot)
        self.assertEqual([n for n in arranged if n['special']], original[2:])
        self.assertEqual(arrange_two_thumbs(arranged)[0], arranged)

    def test_validation_and_asset_writer_reject_same_hand_collisions(self):
        from generate_charts import write_asset
        original = [note(3, 2), note(4, 2)]
        self.assertEqual(len(thumb_conflicts(original)), 1)
        with self.assertRaises(ValueError):
            validate_two_thumbs(original)
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / 'Song.asset'
            path.write_text('untouched')
            with self.assertRaises(ValueError):
                write_asset(path, dict(bpm=120, song_id='test'), original)
            self.assertEqual(path.read_text(), 'untouched')

    def test_one_thumb_can_enter_and_leave_the_entire_centre_path(self):
        original = [note(4, 1.9), note(2, 2, 8, special=True), note(2, 3, 8, special=True), note(0, 3.01)]
        with self.assertRaises(ValueError):
            validate_two_thumbs(original)
        arranged, _ = arrange_two_thumbs(original)
        self.assertEqual(len(arranged), len(original))
        self.assertEqual([n for n in arranged if n['special']], original[1:3])
        self.assertEqual(len({n['lane'] < 2 for n in arranged if not n['special']}), 1)
        validate_two_thumbs(arranged)

    def test_registered_assets_already_obey_both_thumb_limits(self):
        for path in (Path(__file__).resolve().parents[1] / 'Assets/RhythmGame/Songs').glob('*/Song.asset'):
            with self.subTest(song=path.parent.name):
                notes = read_asset_notes(path)
                validate_two_thumbs(notes)
                self.assertEqual(arrange_two_thumbs(notes)[0], notes)


if __name__ == '__main__':
    unittest.main()
