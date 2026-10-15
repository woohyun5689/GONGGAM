namespace Gonggam.Rhythm
{
    // Practice uses the real judgement engine and input pipeline, with its own unsaved session.
    internal static class FirstPlayLesson
    {
        public const string SeenKey = "Gonggam.Onboarding.Pads.v1.Seen";
        public const string CompletedKey = "Gonggam.Onboarding.Pads.v1.Completed";
        public const int Count = 4;
        public const float Approach = 2.4f;
        public static int Lane(int step) => step == 0 ? 0 : step == 1 ? 1 : step == 2 ? 4 : 2;
        public static string Title(int step) => step == 0 ? "탭" : step == 1 ? "홀드" : step == 2 ? "플릭" : "중앙 드래그";
        public static string Instruction(int step, bool keyboard)
        {
            if (keyboard)
                return step == 0 ? "원이 판정선에 오면 D를 누르세요." :
                    step == 1 ? "F를 누르고 연결선 끝까지 유지하세요." :
                    step == 2 ? "화살표가 오면 K를 누른 채 ←를 누르세요." :
                    "Space를 누른 채 ← →로 금색 경로를 따라가세요.";
            return step == 0 ? "원이 판정선에 오면 왼쪽 바깥 패드를 터치하세요." :
                step == 1 ? "왼쪽 안쪽 패드를 누르고 연결선 끝까지 유지하세요." :
                step == 2 ? "파란 화살표가 오면 오른쪽 바깥 패드에서 왼쪽으로 튕기세요." :
                "가운데 패드를 누른 채 좌우로 금색 경로를 따라가세요.";
        }
        public static ChartNote[] Notes(int step)
        {
            switch (step)
            {
                case 0: return new[] { new ChartNote(0, 3) };
                case 1: return new[] { new ChartNote(1, 3, 1), new ChartNote(1, 4.5f, 1) };
                case 2: return new[] { new ChartNote(4, 3, gesture: NoteGesture.FlickLeft) };
                default: return new[] { new ChartNote(2, 3, 1, true),
                    new ChartNote(2, 4.2f, 1, true, -.32f), new ChartNote(2, 5.8f, 1, true, .32f),
                    new ChartNote(2, 7, 1, true) };
            }
        }
    }
}
