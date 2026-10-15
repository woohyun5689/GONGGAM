import unittest
from gesture_patterns import add_side_gestures, validate_side_gestures


class GestureArrangementTests(unittest.TestCase):
    def test_only_side_notes_change_and_all_original_times_are_preserved(self):
        notes = [dict(lane=0, time=2, chainId=1), dict(lane=0, time=2.6, chainId=1),
                 dict(lane=2, time=3, chainId=2, special=True, offset=0),
                 dict(lane=2, time=4, chainId=2, special=True, offset=.3),
                 dict(lane=1, time=6, chainId=0), dict(lane=4, time=11, chainId=0)]
        arranged = add_side_gestures(notes, 120)
        self.assertEqual([{k: v for k, v in n.items() if k != 'gesture'} for n in arranged], notes)
        self.assertEqual([n for n in arranged if n['lane'] == 2], [n for n in notes if n['lane'] == 2])
        self.assertEqual([n for n in arranged if n.get('chainId')], [n for n in notes if n.get('chainId')])
        self.assertEqual(validate_side_gestures(arranged), dict(flick_note_count=2))
        self.assertEqual(arranged, add_side_gestures(notes, 120))

    def test_flicks_avoid_held_paths_and_chords(self):
        notes = [dict(lane=2, time=5, chainId=1, special=True, offset=0),
                 dict(lane=0, time=5.5, chainId=0),
                 dict(lane=2, time=6, chainId=1, special=True, offset=.3),
                 dict(lane=0, time=8, chainId=0), dict(lane=4, time=8, chainId=0),
                 dict(lane=1, time=10, chainId=0)]
        arranged = add_side_gestures(notes, 120)
        self.assertEqual([n['time'] for n in arranged if n.get('gesture') in (2, 3)], [10])

    def test_retired_gesture_is_rejected(self):
        with self.assertRaises(AssertionError):
            validate_side_gestures([dict(lane=0, time=2, chainId=1, gesture=1),
                                    dict(lane=0, time=3, chainId=1, gesture=1)])


if __name__ == '__main__':
    unittest.main()
