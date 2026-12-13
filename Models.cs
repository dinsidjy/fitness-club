using System;

namespace FitnessClub
{
    public class AppUser
    {
        public int UserId { get; set; }
        public string Login { get; set; }
        public string Role { get; set; }
        public int? ClientId { get; set; }
        public int? TrainerId { get; set; }
        public string DisplayName { get; set; }
    }

    public class Captcha
    {
        public string Question { get; private set; }
        private int _answer;

        public Captcha()
        {
            var random = new Random();
            int a = random.Next(2, 10);
            int b = random.Next(1, 9);
            bool subtract = random.Next(0, 2) == 0;
            if (subtract && b > a) { int t = a; a = b; b = t; }
            _answer = subtract ? a - b : a + b;
            Question = subtract ? $"{a} − {b} = ?" : $"{a} + {b} = ?";
        }

        public bool Validate(string input)
        {
            int value;
            return int.TryParse(input, out value) && value == _answer;
        }
    }
}
