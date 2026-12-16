# API flows

The flows in `flows/` are sent by the IDE's Endpoints window. They sign in with the profiles in `api.json`, so those accounts must exist first.

1. Create `http-client.private.env.json` here. Git ignores it. Choose the passwords, except `leaverPassword`: "Delete your account" signs up with that one.

   ```json
   {
     "local": {
       "memberPassword": "...",
       "visitorPassword": "...",
       "systemAdminPassword": "...",
       "leaverPassword": "Correct-Horse-7"
     }
   }
   ```

2. Start the API on its in-memory database, with these environment variables. The last two keep email on your machine.

   ```text
   DevDatabase__Provider=inmemory
   DevDatabase__SystemAdmin__Email=flows.admin@example.com
   DevDatabase__SystemAdmin__Password=<systemAdminPassword>
   EmailSettings__SmtpServer=127.0.0.1
   EmailSettings__Port=1
   ```

3. Register `flows.member@example.com` and `flows.visitor@example.com` with `POST /api/v1/auth/register`, each with its password and its own phone number. Do this after every restart: the in-memory database starts empty.

The "Delete your account" flow registers and deletes `flows.leaver@example.com` itself.

Registering, signing in and adding members allow 20 requests in 10 seconds. Running many flows at once can answer 429; wait a moment and run them again.
